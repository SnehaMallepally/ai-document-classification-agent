using Classifier.Embeddings;
using Classifier.PreProcessing;
using Classifier.Persistence.Repositories;

namespace Classifier.Services;

public class DocumentEmbeddingService
{
    private readonly IDocumentPreprocessor _preprocessor;
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly IEmbeddingRepository _repository;

    public DocumentEmbeddingService(
        IDocumentPreprocessor preprocessor,
        IEmbeddingGenerator embeddingGenerator,
        IEmbeddingRepository repository)
    {
        _preprocessor = preprocessor;
        _embeddingGenerator = embeddingGenerator;
        _repository = repository;
    }

    public async Task BuildAllAsync(
        string documentsRoot,
        bool forceRebuild = false)
    {
        if (!Directory.Exists(documentsRoot))
            throw new DirectoryNotFoundException(documentsRoot);

        if (forceRebuild)
        {
            await _repository.DeleteAllEmbeddingsAsync();
            await _repository.DeleteAllCentroidsAsync();
        }

        foreach (var classDir in Directory.GetDirectories(documentsRoot))
        {
            var className = Path.GetFileName(classDir);

            foreach (var file in Directory.GetFiles(classDir))
            {
                var fileName = Path.GetFileName(file);

                if (!forceRebuild &&
                    await _repository.EmbeddingExistsAsync(fileName))
                {
                    continue;
                }

                if (forceRebuild)
                {
                    await _repository.DeleteEmbeddingForFileAsync(fileName);
                }

                var text = await _preprocessor.ExtractTextAsync(file);

                if (string.IsNullOrWhiteSpace(text))
                    continue;

                var embedding =
                    await _embeddingGenerator.GenerateAsync(text, fileName);

                await _repository.SaveDocumentEmbeddingAsync(
                    className,
                    fileName,
                    embedding.Embedding);
            }
        }

        await _repository.RecomputeCentroidsAsync();
    }

    // Used by the MCP EmbeddingGenerationTool
    public async Task<float[]> GenerateEmbeddingAsync(string documentText)
    {
        if (string.IsNullOrWhiteSpace(documentText))
            throw new ArgumentException(
                "Document text cannot be empty.",
                nameof(documentText));

        var embedding = await _embeddingGenerator.GenerateAsync(
            documentText,
            "runtime");

        return embedding.Embedding;
    }
}