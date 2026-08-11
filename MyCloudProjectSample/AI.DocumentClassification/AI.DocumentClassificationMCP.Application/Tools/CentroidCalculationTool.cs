using System.ComponentModel;
using Classifier.Persistence.Repositories;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

/// <summary>
/// MCP server tool that recalculates the centroid vector for each document
/// class. A centroid is the average of all embeddings belonging to a class
/// and serves as the reference point the classifier compares new documents
/// against (e.g. via cosine similarity).
/// </summary>
[McpServerToolType]
public class CentroidCalculationTool
{
    // Repository that stores embeddings and performs the centroid computation.
    private readonly IEmbeddingRepository _repository;

    // Logger for tracking centroid recomputation progress.
    private readonly ILogger<CentroidCalculationTool> _logger;

    /// <summary>
    /// Initializes the centroid calculation tool with its required
    /// dependencies (injected via the DI container).
    /// </summary>
    public CentroidCalculationTool(
        IEmbeddingRepository repository,
        ILogger<CentroidCalculationTool> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    /// <summary>
    /// Recomputes the centroids for all classes based on every document
    /// embedding currently stored in the database, then reports how many
    /// centroids exist after the update.
    /// </summary>
    /// <returns>A human-readable summary of how many centroids were recomputed.</returns>
    [McpServerTool]
    [Description("Recomputes class centroids from all document embeddings currently stored in the classifier database.")]
    public async Task<string> RecomputeCentroidsAsync()
    {
        _logger.LogInformation("Recomputing class centroids");

        // Delegate the actual math to the repository — it aggregates all
        // stored embeddings per class and persists the updated centroids.
        await _repository.RecomputeCentroidsAsync();

        // Fetch the resulting centroids to report an accurate count back
        // to the caller.
        var centroids = await _repository.GetAllCentroidsAsync();
        var message = $"Recomputed {centroids.Count} class centroid(s).";

        _logger.LogInformation("{Message}", message);

        // Return the summary so the MCP client can display it to the user.
        return message;
    }
}