using System.ComponentModel;
using Classifier.Embeddings;
using Classifier.Persistence.Repositories;
using Classifier.PreProcessing;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

[McpServerToolType]
public class ClassifyAndAddDocumentTool
{
    private readonly IDocumentPreprocessor _preprocessor;
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly ClassifyDocumentTool _classifyDocumentTool;
    private readonly IEmbeddingRepository _repository;
    private readonly CentroidCalculationTool _centroidTool;
    private readonly ILogger<ClassifyAndAddDocumentTool> _logger;

    public ClassifyAndAddDocumentTool(
        IDocumentPreprocessor preprocessor,
        IEmbeddingGenerator embeddingGenerator,
        ClassifyDocumentTool classifyDocumentTool,
        IEmbeddingRepository repository,
        CentroidCalculationTool centroidTool,
        ILogger<ClassifyAndAddDocumentTool> logger)
    {
        _preprocessor = preprocessor;
        _embeddingGenerator = embeddingGenerator;
        _classifyDocumentTool = classifyDocumentTool;
        _repository = repository;
        _centroidTool = centroidTool;
        _logger = logger;
    }

    [McpServerTool]
    [Description(
        "Classifies a user document, stores it under the predicted class, and updates centroids.")]
    public async Task<ClassifyAndAddDocumentResult> ClassifyAndAddDocumentAsync(
        [Description("Absolute path of the document to classify and add.")]
        string filePath,

        [Description("Minimum score required before adding the document to training data.")]
        double minimumScore = 0.80,

        [Description("Maximum number of matching classes to return.")]
        int top = 5)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException(
                "File path is required.",
                nameof(filePath));
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException(
                "Document not found.",
                filePath);
        }

        if (minimumScore < 0 || minimumScore > 1)
        {
            throw new ArgumentException(
                "Minimum score must be between 0 and 1.",
                nameof(minimumScore));
        }

        if (top <= 0)
        {
            throw new ArgumentException(
                "Top must be greater than zero.",
                nameof(top));
        }

        _logger.LogInformation(
            "Classifying and adding document {FilePath}",
            filePath);

        // Step 1: Extract the document text.
        var text = await _preprocessor.ExtractTextAsync(filePath);

        // Step 2: Generate the document embedding.
        var embedding = await _embeddingGenerator.GenerateAsync(
            text,
            Path.GetFileName(filePath));

        // Step 3: Reuse the existing classification pipeline.
        var classification = await _classifyDocumentTool.ClassifyEmbeddingAsync(
            embedding.Embedding,
            top);

        if (classification.Matches.Count == 0)
        {
            throw new InvalidOperationException(
                "No class centroids available.");
        }

        var predictedClass = classification.PredictedClass;
        var score = classification.Score;
        var addedToTrainingSet = score >= minimumScore;

        var repositoryKey =
            $"{predictedClass}/{Path.GetFileName(filePath)}";

        // Step 4: Add the document to the predicted class
        // only when the confidence is high enough.
        if (addedToTrainingSet)
        {
            if (await _repository.EmbeddingExistsAsync(repositoryKey))
            {
                await _repository.DeleteEmbeddingForFileAsync(
                    repositoryKey);
            }

            await _repository.SaveDocumentEmbeddingAsync(
                predictedClass,
                repositoryKey,
                embedding.Embedding);

            // Step 5: Update the class centroid because
            // a new training document was added.
            await _centroidTool.RecomputeCentroidsAsync();
        }

        var message = addedToTrainingSet
            ? "Document added to the predicted class and centroids were updated."
            : "Document was classified but not added because the score is below the minimum threshold.";

        return new ClassifyAndAddDocumentResult(
            predictedClass,
            score,
            addedToTrainingSet,
            message,
            classification.Matches);
    }
}

public sealed record ClassifyAndAddDocumentResult(
    string PredictedClass,
    double Score,
    bool AddedToTrainingSet,
    string Message,
    IReadOnlyList<SimilarityResult> Matches);