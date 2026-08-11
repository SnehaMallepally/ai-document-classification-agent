using System.ComponentModel;
using Classifier.PreProcessing;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

/// <summary>
/// Extracts and preprocesses text from supported documents.
/// </summary>
[McpServerToolType]
public class PreprocessTool
{
    private readonly IDocumentPreprocessor _preprocessor;
    private readonly ILogger<PreprocessTool> _logger;

    public PreprocessTool(
        IDocumentPreprocessor preprocessor,
        ILogger<PreprocessTool> logger)
    {
        _preprocessor = preprocessor;
        _logger = logger;
    }

    /// <summary>
    /// Extracts text from the specified document.
    /// </summary>
    /// <param name="filePath">The path of the document.</param>
    /// <returns>The extracted document text.</returns>
    [McpServerTool]
    [Description("Extracts and preprocesses text from a document.")]
    public async Task<string> PreprocessDocumentAsync(
        [Description("Absolute path of the document to preprocess.")] string filePath)
    {
        _logger.LogInformation("PreprocessDocumentAsync invoked for {FilePath}", filePath);

        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path is required.", nameof(filePath));

        if (!File.Exists(filePath))
            throw new FileNotFoundException("Document not found.", filePath);

        var extractedText = await _preprocessor.ExtractTextAsync(filePath);

        // A document that yields almost no text (a scanned page where OCR found
        // only figure labels, for example) produces a meaningless embedding that
        // would pollute its class centroid.
        const int MinimumUsefulLength = 200;

        if (string.IsNullOrWhiteSpace(extractedText) ||
            extractedText.Trim().Length < MinimumUsefulLength)
        {
            throw new InvalidOperationException(
                $"'{Path.GetFileName(filePath)}' yielded only "
                + $"{extractedText?.Trim().Length ?? 0} characters of text. "
                + "It cannot be used for training or classification.");
        }

        _logger.LogInformation(
            "Extracted {Length} characters from {FilePath}",
            extractedText.Trim().Length, filePath);

        return extractedText;
        
        _logger.LogInformation("Text extraction completed for {FilePath}", filePath);

        return extractedText;
    }
}
