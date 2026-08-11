using System.ComponentModel;
using Classifier.Embeddings;
using ModelContextProtocol.Server;

namespace Classifier.Tools;

/// <summary>
/// Classifies plain text using the shared two-stage classification pipeline.
/// </summary>
[McpServerToolType]
public class ClassifyTextTool
{
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly ClassifyDocumentTool _classifyDocumentTool;
    private readonly ILogger<ClassifyTextTool> _logger;

    public ClassifyTextTool(
        IEmbeddingGenerator embeddingGenerator,
        ClassifyDocumentTool classifyDocumentTool,
        ILogger<ClassifyTextTool> logger)
    {
        _embeddingGenerator = embeddingGenerator;
        _classifyDocumentTool = classifyDocumentTool;
        _logger = logger;
    }

    /// <summary>
    /// Classifies free text and returns the predicted class plus the most similar
    /// stored document within that class.
    /// </summary>
    /// <param name="text">The text to classify.</param>
    /// <param name="top">Maximum number of candidate classes to report.</param>
    /// <returns>The classification result including the best matching document.</returns>
    [McpServerTool]
    [Description(
        "Classifies plain text: predicts its class, then finds the most similar stored document in that class.")]
    public async Task<ClassifyDocumentResult> ClassifyTextAsync(
        [Description("Plain text to classify.")] string text,
        [Description("Maximum number of matching classes to return.")] int top = 5)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException(
                "Text is required.",
                nameof(text));
        }

        if (top <= 0)
        {
            throw new ArgumentException(
                "Top must be greater than zero.",
                nameof(top));
        }

        _logger.LogInformation("Classifying plain text input");

        var embedding = await _embeddingGenerator.GenerateAsync(
            text,
            "runtime-text");

        return await _classifyDocumentTool.ClassifyEmbeddingAsync(
            embedding.Embedding,
            top);
    }
}