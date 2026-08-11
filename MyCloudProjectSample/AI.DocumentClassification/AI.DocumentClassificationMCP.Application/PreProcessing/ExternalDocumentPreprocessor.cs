using Daenet.DocumentParser;
using Daenet.DocumentParser.DocumentParsers;
using Microsoft.Extensions.Logging;

namespace Classifier.PreProcessing;

/// <summary>
/// Extracts text from documents using the external parser library.
/// Supports PDF, DOCX, TXT, and images with OCR.
/// </summary>
public class ExternalDocumentPreprocessor : IDocumentPreprocessor
{
    /// <summary>
    /// Parser used to extract text from documents.
    /// </summary>
    private readonly Parser _parser;
    private readonly ILogger<ExternalDocumentPreprocessor> _logger;

    /// <summary>
    /// Initializes the parser with configuration settings.
    /// </summary>
    public ExternalDocumentPreprocessor(
        ILogger<ExternalDocumentPreprocessor> logger,
        ILoggerFactory loggerFactory)
    {
        _logger = logger;

        var config = new DocumentParserConfig
        {
            InFolder = "Documents",
            OutFolder = "Output",
            FileSeparatorInContent = "\n\n",

            OcrParserConfig = new OcrParserConfig
            {
                TessarectFilePath = AppContext.BaseDirectory,
                OcrParserLanguage = "eng"
            }
        };

        _parser = new Parser(config, loggerFactory);
    }

    /// <summary>
    /// Extracts text from the given document file.
    /// </summary>
    /// <param name="filePath">Path of the file.</param>
    /// <returns>Extracted text content.</returns>
    public async Task<string> ExtractTextAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException(nameof(filePath));

        if (!File.Exists(filePath))
            throw new FileNotFoundException(filePath);

        _logger.LogInformation("Processing document {FileName}", Path.GetFileName(filePath));

        try
        {
            var text = await _parser.ParseFileAsync(filePath);

            _logger.LogInformation("Document processed successfully: {FileName}", Path.GetFileName(filePath));

            return text;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Document preprocessing failed for {FileName}", Path.GetFileName(filePath));
            throw new InvalidOperationException(
                $"Document preprocessing failed for '{Path.GetFileName(filePath)}'.",
                ex);
        }
    }
}
