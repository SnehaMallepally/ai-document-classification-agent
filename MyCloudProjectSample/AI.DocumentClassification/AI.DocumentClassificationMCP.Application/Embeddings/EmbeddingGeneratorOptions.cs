namespace Classifier.Embeddings;

public sealed class EmbeddingGeneratorOptions
{
    public string Provider { get; init; } = "OpenAI";

    public string? ApiKey { get; init; }

    public string? Endpoint { get; init; }

    public string Model { get; init; } = "text-embedding-3-large";

    public string? DeploymentName { get; init; }

    public string ApiVersion { get; init; } = "2024-02-01";

    public int TimeoutSeconds { get; init; } = 30;

    public bool UseAzureOpenAI =>
        string.Equals(Provider, "AzureOpenAI", StringComparison.OrdinalIgnoreCase);
}
