using System.ComponentModel;
using Classifier.Embeddings;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

/// <summary>
/// Generates vector embeddings from extracted document text.
/// </summary>
/// <remarks>
/// Exposes two entry points. <see cref="GenerateVectorAsync"/> returns the raw
/// vector and is used internally by other tools. The MCP-facing
/// <see cref="GenerateEmbeddingAsync"/> returns only a short summary, because a
/// 3072-dimension vector cannot usefully be passed through a language model.
/// </remarks>
[McpServerToolType]
public class EmbeddingGenerationTool
{
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly ILogger<EmbeddingGenerationTool> _logger;

    public EmbeddingGenerationTool(
        IEmbeddingGenerator embeddingGenerator,
        ILogger<EmbeddingGenerationTool> logger)
    {
        _embeddingGenerator = embeddingGenerator;
        _logger = logger;
    }

    /// <summary>
    /// Generates the raw embedding vector. Internal use only — not an MCP tool.
    /// </summary>
    /// <param name="documentText">The extracted document text.</param>
    /// <returns>The embedding vector.</returns>
    public async Task<float[]> GenerateVectorAsync(string documentText)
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

    /// <summary>
    /// Generates an embedding for the provided text and reports its dimensions.
    /// </summary>
    /// <param name="documentText">The extracted document text.</param>
    /// <returns>A short confirmation describing the generated vector.</returns>
    [McpServerTool]
    [Description("Generates a semantic embedding from extracted text and reports its dimensions. The vector itself is held server-side and used by the classification and search tools.")]
    public async Task<string> GenerateEmbeddingAsync(
        [Description("Extracted document text.")]
        string documentText)
    {
        _logger.LogInformation("GenerateEmbeddingAsync invoked");

        var vector = await GenerateVectorAsync(documentText);

        var preview = documentText.Length <= 60
            ? documentText
            : documentText[..60] + "...";

        return $"Embedding generated successfully. "
             + $"Dimensions: {vector.Length}. "
             + $"Source text length: {documentText.Length} characters. "
             + $"Preview: \"{preview}\"";
    }
}