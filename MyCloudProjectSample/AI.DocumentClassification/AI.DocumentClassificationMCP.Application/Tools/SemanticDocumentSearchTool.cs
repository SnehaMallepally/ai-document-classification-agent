using System.ComponentModel;
using Agent.Similarity;
using Classifier.Embeddings;
using Classifier.Persistence.Repositories;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

[McpServerToolType]
public class SemanticDocumentSearchTool
{
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly IEmbeddingRepository _repository;
    private readonly ISimilarityMetric _similarityMetric;
    private readonly ILogger<SemanticDocumentSearchTool> _logger;

    public SemanticDocumentSearchTool(
        IEmbeddingGenerator embeddingGenerator,
        IEmbeddingRepository repository,
        ISimilarityMetric similarityMetric,
        ILogger<SemanticDocumentSearchTool> logger)
    {
        _embeddingGenerator = embeddingGenerator;
        _repository = repository;
        _similarityMetric = similarityMetric;
        _logger = logger;
    }

    [McpServerTool]
    [Description("Finds stored documents that are semantically related to a natural language query.")]
    public async Task<IReadOnlyList<DocumentSearchResult>> SearchDocumentsAsync(
        [Description("Natural language query to search for.")] string query,
        [Description("Maximum number of matching documents to return.")] int top = 5)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new ArgumentException("Search query is required.", nameof(query));
        }

        if (top <= 0)
        {
            throw new ArgumentException("Top must be greater than zero.", nameof(top));
        }

        var queryEmbedding = await _embeddingGenerator.GenerateAsync(query, "runtime-query");
        var documentEmbeddings = await _repository.GetAllDocumentEmbeddingsAsync();

        var results = documentEmbeddings
            .Where(entity => entity.Embedding.Length > 0)
            .Select(entity => new DocumentSearchResult(
                entity.Document.FileName,
                entity.Document.Class.Name,
                _similarityMetric.Compute(queryEmbedding.Embedding, entity.Embedding)))
            .OrderByDescending(result => result.Score)
            .Take(top)
            .ToList();

        _logger.LogInformation("Semantic search returned {Count} document(s)", results.Count);

        return results;
    }
}

public sealed record DocumentSearchResult(
    string FileName,
    string ClassName,
    double Score);
