using System.ComponentModel;
using Agent;
using Classifier.Embeddings;
using Classifier.Persistence.Repositories;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

/// <summary>
/// Compares a query against stored class centroids and ranks the classes.
/// </summary>
/// <remarks>
/// This is Stage 1 of the two-stage retrieval pipeline. The MCP-facing method
/// accepts natural language text; <see cref="RankClassesAsync"/> accepts a
/// pre-computed vector and is used internally by the classification tools.
/// </remarks>
[McpServerToolType]
public class SimilarityCheckTool
{
    private readonly AgentSimilarityMatcher _matcher;
    private readonly IEmbeddingRepository _repository;
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly ILogger<SimilarityCheckTool> _logger;

    public SimilarityCheckTool(
        AgentSimilarityMatcher matcher,
        IEmbeddingRepository repository,
        IEmbeddingGenerator embeddingGenerator,
        ILogger<SimilarityCheckTool> logger)
    {
        _matcher = matcher;
        _repository = repository;
        _embeddingGenerator = embeddingGenerator;
        _logger = logger;
    }

    /// <summary>
    /// Ranks stored document classes by similarity to a natural language query.
    /// </summary>
    /// <param name="queryText">The text to compare against the stored classes.</param>
    /// <param name="top">The maximum number of classes to return.</param>
    /// <returns>Classes ranked by similarity, highest first.</returns>
    [McpServerTool]
    [Description("Ranks stored document classes by how closely they match the given text. Returns class names with similarity scores.")]
    public async Task<IReadOnlyList<SimilarityResult>> SimilarityCheckAsync(
        [Description("Text or query to compare against the stored document classes.")]
        string queryText,
        [Description("Maximum number of matching classes to return.")]
        int top = 5)
    {
        if (string.IsNullOrWhiteSpace(queryText))
        {
            throw new ArgumentException("Query text is required.", nameof(queryText));
        }

        _logger.LogInformation("SimilarityCheck invoked for query text");

        var embedding = await _embeddingGenerator.GenerateAsync(queryText, "runtime-query");

        return await RankClassesAsync(embedding.Embedding, top);
    }

    /// <summary>
    /// Ranks stored class centroids against a pre-computed embedding vector.
    /// Internal use only — not exposed as an MCP tool.
    /// </summary>
    /// <param name="embedding">The query embedding vector.</param>
    /// <param name="top">The maximum number of classes to return.</param>
    /// <returns>Classes ranked by similarity, highest first.</returns>
    public async Task<IReadOnlyList<SimilarityResult>> RankClassesAsync(
        float[] embedding,
        int top = 5)
    {
        if (embedding is null || embedding.Length == 0)
        {
            throw new ArgumentException("Embedding vector is required.", nameof(embedding));
        }

        var centroids = await LoadCentroidsAsync();

        if (centroids.Count == 0)
        {
            _logger.LogWarning("No class centroids are stored. Run training first.");
            return Array.Empty<SimilarityResult>();
        }

        // Guard against mixed embedding models: a centroid built with a
        // different model has a different dimension and would throw.
        var comparable = centroids
            .Where(centroid => centroid.Embedding.Length == embedding.Length)
            .ToList();

        if (comparable.Count == 0)
        {
            throw new InvalidOperationException(
                $"No stored centroid matches the query vector size ({embedding.Length}). "
                + "This usually means the embedding model changed after training. "
                + "Retrain with the current model.");
        }

        var query = new DocumentEmbedding
        {
            FileName = "runtime",
            Embedding = embedding,
            VectorSize = embedding.Length,
            CreatedUtc = DateTime.UtcNow
        };

        var results = Execute(query, comparable, top)
            .Select(result => new SimilarityResult(result.ClassName, result.Score))
            .ToList();

        _logger.LogInformation("Ranked {Count} class centroid(s)", results.Count);

        return results;
    }

    /// <summary>
    /// Computes similarity scores between the query embedding and class centroids.
    /// </summary>
    public IReadOnlyList<(string ClassName, double Score)> Execute(
        DocumentEmbedding query,
        IEnumerable<ClassCentroid> centroids,
        int top = 5)
    {
        return _matcher.RankTopClasses(query, centroids, top);
    }

    /// <summary>
    /// Loads all valid class centroids from the repository.
    /// </summary>
    private async Task<IReadOnlyList<ClassCentroid>> LoadCentroidsAsync()
    {
        var centroidEntities = await _repository.GetAllCentroidsAsync();

        return centroidEntities
            .Where(entity => entity.Centroid.Length > 0)
            .Select(entity => new ClassCentroid
            {
                ClassName = entity.Class.Name,
                Embedding = entity.Centroid,
                VectorSize = entity.Centroid.Length,
                CreatedUtc = entity.CreatedAt
            })
            .ToList();
    }
}

/// <summary>
/// Represents the similarity score of a matched document class.
/// </summary>
public sealed record SimilarityResult(string ClassName, double Score);