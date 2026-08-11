using Classifier.Interfaces;
using System.ComponentModel;
using Agent.Similarity;
using Classifier.Embeddings;
using Classifier.Persistence.Repositories;
using Classifier.PreProcessing;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

/// <summary>
/// Classifies documents using the two-stage retrieval pipeline: the query is first
/// matched against class centroids, then against the individual documents of the
/// winning class.
/// </summary>
[McpServerToolType]
public class ClassifyDocumentTool
{
    /// <summary>Minimum class score required before a prediction is reported.</summary>
    public const double MinimumScoreThreshold = 0.15;

    private readonly IDocumentPreprocessor _preprocessor;
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly SimilarityCheckTool _similarityCheckTool;
    private readonly IEmbeddingRepository _repository;
    private readonly ISimilarityMetric _similarityMetric;
    private readonly ILogger<ClassifyDocumentTool> _logger;
    private readonly IBlobDocumentService _blobDocumentService;

    public ClassifyDocumentTool(
    IDocumentPreprocessor preprocessor,
    IEmbeddingGenerator embeddingGenerator,
    SimilarityCheckTool similarityCheckTool,
    IEmbeddingRepository repository,
    ISimilarityMetric similarityMetric,
    IBlobDocumentService blobDocumentService,
    ILogger<ClassifyDocumentTool> logger)
    {
        _preprocessor = preprocessor;
        _embeddingGenerator = embeddingGenerator;
        _similarityCheckTool = similarityCheckTool;
        _repository = repository;
        _similarityMetric = similarityMetric;
        _blobDocumentService = blobDocumentService;
        _logger = logger;
    }

    /// <summary>
    /// Classifies a document file and returns the predicted class plus the most
    /// similar document within that class.
    /// </summary>
    /// <param name="filePath">Absolute path of the document to classify.</param>
    /// <param name="top">Maximum number of candidate classes to report.</param>
    /// <returns>The classification result including the best matching document.</returns>
    [McpServerTool]
    [Description(
    "Classifies a document from a local file path or Azure Blob Storage SAS URL. " +
    "Predicts its class from stored centroids, then finds the most similar document within that class.")]
    public async Task<ClassifyDocumentResult> ClassifyDocumentAsync(
    [Description(
        "Local document path or Azure Blob Storage SAS URL.")]
    string filePath,

    [Description(
        "Maximum number of matching classes to return.")]
    int top = 5)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException(
                "Document path or Blob URL is required.",
                nameof(filePath));
        }

        if (top <= 0)
        {
            throw new ArgumentException(
                "Top must be greater than zero.",
                nameof(top));
        }

        string localFilePath = filePath;
        bool temporaryFile = false;

        // Check whether the input is an HTTPS URL.
        if (Uri.TryCreate(
                filePath,
                UriKind.Absolute,
                out var uri) &&
            uri.Scheme.Equals(
                Uri.UriSchemeHttps,
                StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation(
                "Blob URL detected. Downloading document.");

            localFilePath =
                await _blobDocumentService.DownloadToTemporaryFileAsync(
                    filePath);

            temporaryFile = true;
        }

        if (!File.Exists(localFilePath))
        {
            throw new FileNotFoundException(
                "Document not found.",
                localFilePath);
        }

        try
        {
            _logger.LogInformation(
                "Classifying document {FilePath}",
                localFilePath);

            var text =
                await _preprocessor.ExtractTextAsync(localFilePath);

            var embedding =
                await _embeddingGenerator.GenerateAsync(
                    text,
                    Path.GetFileName(localFilePath));

            return await ClassifyEmbeddingAsync(
                embedding.Embedding,
                top);
        }
        finally
        {
            // Delete the temporary file downloaded from Blob Storage.
            if (temporaryFile)
            {
                try
                {
                    File.Delete(localFilePath);

                    _logger.LogInformation(
                        "Temporary Blob file deleted: {FilePath}",
                        localFilePath);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Could not delete temporary file {FilePath}",
                        localFilePath);
                }
            }
        }
    }
    /// <summary>
    /// Runs both retrieval stages against a pre-computed embedding vector.
    /// Shared by the document, text and cloud classification paths.
    /// </summary>
    /// <param name="embedding">The query embedding.</param>
    /// <param name="top">Maximum number of candidate classes to report.</param>
    /// <returns>The classification result including the best matching document.</returns>
    public async Task<ClassifyDocumentResult> ClassifyEmbeddingAsync(
        float[] embedding,
        int top = 5)
    {
        // --- Stage 1: rank the class centroids ---
        var matches = await _similarityCheckTool.RankClassesAsync(embedding, top);

        if (matches.Count == 0)
        {
            return new ClassifyDocumentResult(
                "Unknown", 0d, null, 0d, matches,
                "No class centroids are stored. Run training first.");
        }

        var predictedClass = matches[0].ClassName;
        var classScore = matches[0].Score;

        if (classScore < MinimumScoreThreshold)
        {
            _logger.LogWarning(
                "Best class score {Score} is below the {Threshold} threshold",
                classScore, MinimumScoreThreshold);

            return new ClassifyDocumentResult(
                predictedClass, classScore, null, 0d, matches,
                "No relevant document found (below threshold).");
        }

        // --- Stage 2: rank documents inside the winning class ---
        var documents = await _repository.GetDocumentEmbeddingsByClassAsync(predictedClass);

        string? bestDocument = null;
        double bestDocumentScore = 0d;

        foreach (var document in documents)
        {
            // Skip vectors produced by a different embedding model.
            if (document.Embedding.Length != embedding.Length)
                continue;

            var score = _similarityMetric.Compute(embedding, document.Embedding);

            if (bestDocument is null || score > bestDocumentScore)
            {
                bestDocumentScore = score;
                bestDocument = document.Document.FileName;
            }
        }

        _logger.LogInformation(
            "Predicted class {Class} ({ClassScore:F4}); best document {Document} ({DocScore:F4})",
            predictedClass, classScore, bestDocument ?? "none", bestDocumentScore);

        return new ClassifyDocumentResult(
            predictedClass,
            classScore,
            bestDocument,
            bestDocumentScore,
            matches,
            bestDocument is null
                ? "Class predicted, but the class contains no comparable documents."
                : "Classification completed.");
    }
}

/// <summary>
/// Represents the result of the two-stage classification.
/// </summary>
public sealed record ClassifyDocumentResult(
    string PredictedClass,
    double Score,
    string? BestMatchingDocument,
    double BestDocumentScore,
    IReadOnlyList<SimilarityResult> Matches,
    string Message);