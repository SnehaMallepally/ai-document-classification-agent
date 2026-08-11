using System.ComponentModel;
using Classifier.Persistence.Repositories;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

/// <summary>
/// Retrieves the stored text of documents in a class so the agent can answer
/// questions from document content rather than file names alone.
/// </summary>
[McpServerToolType]
public class ReadClassDocumentsTool
{
    /// <summary>Characters returned per document, to bound the response size.</summary>
    private const int ExcerptLength = 3000;

    private readonly IEmbeddingRepository _repository;
    private readonly ILogger<ReadClassDocumentsTool> _logger;

    public ReadClassDocumentsTool(
        IEmbeddingRepository repository,
        ILogger<ReadClassDocumentsTool> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    /// <summary>
    /// Returns text excerpts from the documents of a class.
    /// </summary>
    /// <param name="className">Exact class name, as returned by classification.</param>
    /// <param name="maxDocuments">Maximum number of documents to return.</param>
    /// <returns>File names paired with text excerpts.</returns>
    [McpServerTool]
    [Description("Reads the stored text of documents in a class. Use this to answer questions about what the documents actually say, such as extracting keywords or summarising a topic.")]
    public async Task<IReadOnlyList<DocumentContent>> ReadClassDocumentsAsync(
        [Description("Exact class name, for example 'GreetingsAndCommunication'.")]
        string className,
        [Description("Maximum number of documents to return.")]
        int maxDocuments = 3)
    {
        if (string.IsNullOrWhiteSpace(className))
            throw new ArgumentException("Class name is required.", nameof(className));

        var documents = await _repository.GetDocumentsWithContentByClassAsync(className);

        if (documents.Count == 0)
        {
            throw new InvalidOperationException(
                $"No stored text found for class '{className}'. "
                + "Documents trained before text storage was added have no content.");
        }

        _logger.LogInformation(
            "Returning content for {Count} document(s) in class {ClassName}",
            Math.Min(maxDocuments, documents.Count), className);

        return documents
            .Take(Math.Max(1, maxDocuments))
            .Select(d => new DocumentContent(
                d.FileName,
                d.Content!.Length <= ExcerptLength
                    ? d.Content
                    : d.Content[..ExcerptLength] + "..."))
            .ToList();
    }
}

/// <summary>A document's file name and a text excerpt.</summary>
public sealed record DocumentContent(string FileName, string Excerpt);