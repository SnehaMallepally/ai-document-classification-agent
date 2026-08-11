using AI.DocumentClassification.McpTools.Tools;
using Classifier.Persistence.Repositories;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace Classifier.Tools;

/// <summary>
/// MCP server tool that performs bulk training of the document classifier.
/// It scans folders, preprocesses supported documents, generates embeddings,
/// persists the embeddings, and finally recomputes class centroids.
/// </summary>
[McpServerToolType]
public class BulkTrainingTool
{
    // Tool responsible for extracting and cleaning text from raw documents.
    private readonly PreprocessTool _preprocessTool;

    // Tool responsible for converting preprocessed text into vector embeddings.
    private readonly EmbeddingGenerationTool _embeddingTool;

    // Repository used to check for existing embeddings and persist new ones.
    private readonly IEmbeddingRepository _repository;

    // Tool that recalculates class centroids after new embeddings are stored.
    private readonly CentroidCalculationTool _centroidTool;

    // Logger for tracking progress and errors during bulk training.
    private readonly ILogger<BulkTrainingTool> _logger;

    public BulkTrainingTool(
        PreprocessTool preprocessTool,
        EmbeddingGenerationTool embeddingTool,
        IEmbeddingRepository repository,
        CentroidCalculationTool centroidTool,
        ILogger<BulkTrainingTool> logger)
    {
        _preprocessTool = preprocessTool;
        _embeddingTool = embeddingTool;
        _repository = repository;
        _centroidTool = centroidTool;
        _logger = logger;
    }

    /// <summary>
    /// Processes every supported document in the given folder for the
    /// specified class.
    /// </summary>
    [McpServerTool]
    [Description(
        "Processes all supported documents in a folder and stores their embeddings.")]
    public async Task<string> TrainFolderAsync(
        [Description("Folder containing the documents.")]
        string folderPath,

        [Description("Document class name.")]
        string className)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
            throw new ArgumentException("Folder path is required.");

        if (string.IsNullOrWhiteSpace(className))
            throw new ArgumentException("Class name is required.");

        var files = UploadDocumentsTool.UploadDocuments(folderPath);

        int processed = 0;
        int skipped = 0;
        int failed = 0;

        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);

            // Preserve the existing repository-key behavior of this method.
            var repositoryKey = fileName;

            var result = await ProcessTrainingFileAsync(
                file,
                className,
                repositoryKey);

            switch (result)
            {
                case TrainingFileResult.Processed:
                    processed++;
                    break;

                case TrainingFileResult.Skipped:
                    skipped++;
                    break;

                case TrainingFileResult.Failed:
                    failed++;
                    break;
            }
        }

        await _centroidTool.RecomputeCentroidsAsync();

        return $"""
            Bulk training completed.

            Processed : {processed}
            Skipped   : {skipped}
            Failed    : {failed}

            Centroids updated successfully.
            """;
    }

    /// <summary>
    /// Processes categorized training data where each subfolder name
    /// represents the document class.
    /// </summary>
    [McpServerTool]
    [Description(
        "Processes categorized training data where each subfolder name is the document class.")]
    public async Task<string> TrainClassFoldersAsync(
        [Description(
            "Root folder containing one subfolder per document class.")]
        string rootFolderPath)
    {
        if (string.IsNullOrWhiteSpace(rootFolderPath))
            throw new ArgumentException("Root folder path is required.");

        if (!Directory.Exists(rootFolderPath))
            throw new DirectoryNotFoundException(rootFolderPath);

        var classFolders = Directory
            .GetDirectories(rootFolderPath)
            .OrderBy(path => path)
            .ToList();

        if (classFolders.Count == 0)
        {
            throw new InvalidOperationException(
                "No class folders were found. " +
                "Create one subfolder per class and place training documents inside each subfolder.");
        }

        int classCount = 0;
        int processed = 0;
        int skipped = 0;
        int failed = 0;

        foreach (var classFolder in classFolders)
        {
            var className = Path.GetFileName(classFolder);

            var files = UploadDocumentsTool.UploadDocuments(classFolder);

            if (files.Count == 0)
            {
                _logger.LogWarning(
                    "No supported files found for class folder {ClassFolder}",
                    classFolder);

                continue;
            }

            classCount++;

            foreach (var file in files)
            {
                var fileName = Path.GetFileName(file);

                // Preserve the existing repository-key behavior of this method.
                var repositoryKey = $"{className}/{fileName}";

                var result = await ProcessTrainingFileAsync(
                    file,
                    className,
                    repositoryKey);

                switch (result)
                {
                    case TrainingFileResult.Processed:
                        processed++;
                        break;

                    case TrainingFileResult.Skipped:
                        skipped++;
                        break;

                    case TrainingFileResult.Failed:
                        failed++;
                        break;
                }
            }
        }

        await _centroidTool.RecomputeCentroidsAsync();

        return $"""
            Class folder training completed.

            Classes  : {classCount}
            Processed: {processed}
            Skipped  : {skipped}
            Failed   : {failed}

            Centroids updated successfully.
            """;
    }

    /// <summary>
    /// Performs the common per-file training pipeline:
    /// check existing embedding -> preprocess -> generate embedding -> save.
    /// </summary>
    private async Task<TrainingFileResult> ProcessTrainingFileAsync(
        string file,
        string className,
        string repositoryKey)
    {
        try
        {
            var fileName = Path.GetFileName(file);

            // Skip files that already have an embedding.
            if (await _repository.EmbeddingExistsAsync(repositoryKey))
            {
                _logger.LogInformation(
                    "Skipping already trained file {File}",
                    fileName);

                return TrainingFileResult.Skipped;
            }

            _logger.LogInformation(
                "Training file {File} as class {ClassName}",
                fileName,
                className);

            // Step 1: Extract and preprocess document text.
            var text =
                await _preprocessTool.PreprocessDocumentAsync(file);

            // Step 2: Generate the embedding.
            var embedding =
                await _embeddingTool.GenerateVectorAsync(text);

            // Step 3: Store the embedding.
            await _repository.SaveDocumentEmbeddingAsync(
                className,
                repositoryKey,
                embedding,
                text);

            return TrainingFileResult.Processed;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed training file {File} as class {ClassName}",
                file,
                className);

            return TrainingFileResult.Failed;
        }
    }

    private enum TrainingFileResult
    {
        Processed,
        Skipped,
        Failed
    }
}