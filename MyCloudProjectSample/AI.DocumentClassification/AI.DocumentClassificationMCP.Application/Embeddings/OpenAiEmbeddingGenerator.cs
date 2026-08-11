using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Classifier.Embeddings;

/// <summary>
/// Generates embeddings using OpenAI API.
/// Sends text to OpenAI and converts the response into a DocumentEmbedding.
/// </summary>
public sealed class OpenAiEmbeddingGenerator : IEmbeddingGenerator
{
    private readonly HttpClient _httpClient;
    private readonly EmbeddingGeneratorOptions _options;

    /// <summary>
    /// Initializes the generator with the provided API configuration.
    /// </summary>
    /// <param name="options">Embedding API configuration.</param>
    public OpenAiEmbeddingGenerator(EmbeddingGeneratorOptions options)
    {
        _options = options;

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new InvalidOperationException(
                "Embedding API key is required. Set OpenAI:ApiKey, AzureOpenAI:ApiKey, OPENAI_API_KEY, or AZURE_OPENAI_API_KEY.");
        }

        var handler = new HttpClientHandler
        {
            UseCookies = false
        };

        _httpClient = new HttpClient(handler)
        {
            BaseAddress = BuildBaseAddress(_options),
            Timeout = TimeSpan.FromSeconds(Math.Max(5, _options.TimeoutSeconds))
        };

        if (_options.UseAzureOpenAI)
        {
            _httpClient.DefaultRequestHeaders.Add("api-key", _options.ApiKey);
        }
        else
        {
            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        }
    }

    /// <summary>
    /// Sends text to OpenAI and generates an embedding vector.
    /// </summary>
    /// <param name="text">The input text.</param>
    /// <param name="fileName">Name of the file.</param>
    /// <returns>A DocumentEmbedding with the generated vector.</returns>
    public async Task<DocumentEmbedding> GenerateAsync(
        string text,
        string fileName
    )
    {
        var payload = new Dictionary<string, object>
        {
            ["input"] = text
        };

        if (!_options.UseAzureOpenAI)
        {
            payload["model"] = _options.Model;
        }

        var json = JsonSerializer.Serialize(payload);

        using var content = new StringContent(
            json,
            Encoding.UTF8
        );
        content.Headers.ContentType =
            new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

        var requestPath = BuildEmbeddingsPath(_options);
        var response = await PostWithRetryAsync(requestPath, content);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException(
                $"Embedding request failed with {(int)response.StatusCode} {response.ReasonPhrase}: {errorBody}");
        }

        var responseJson = await response.Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(responseJson);

        var embeddingArray = doc
            .RootElement
            .GetProperty("data")[0]
            .GetProperty("embedding")
            .EnumerateArray()
            .Select(x => x.GetSingle())
            .ToArray();

        return new DocumentEmbedding
        {
            FileName = fileName,
            VectorSize = embeddingArray.Length,
            Embedding = embeddingArray,
            CreatedUtc = DateTime.UtcNow
        };
    }

    private static Uri BuildBaseAddress(EmbeddingGeneratorOptions options)
    {
        if (!options.UseAzureOpenAI)
        {
            return new Uri("https://api.openai.com/");
        }

        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            throw new InvalidOperationException(
                "Azure OpenAI endpoint is required. Set AzureOpenAI:Endpoint or AZURE_OPENAI_ENDPOINT.");
        }

        return new Uri(options.Endpoint.EndsWith('/') ? options.Endpoint : $"{options.Endpoint}/");
    }

    private static string BuildEmbeddingsPath(EmbeddingGeneratorOptions options)
    {
        if (!options.UseAzureOpenAI)
        {
            return "v1/embeddings";
        }

        if (string.IsNullOrWhiteSpace(options.DeploymentName))
        {
            throw new InvalidOperationException(
                "Azure OpenAI embedding deployment is required. Set AzureOpenAI:DeploymentName or AZURE_OPENAI_EMBEDDING_DEPLOYMENT.");
        }

        return $"openai/deployments/{Uri.EscapeDataString(options.DeploymentName)}/embeddings?api-version={Uri.EscapeDataString(options.ApiVersion)}";
    }

    private async Task<HttpResponseMessage> PostWithRetryAsync(
        string requestPath,
        HttpContent content)
    {
        const int maxAttempts = 2;
        Exception? lastException = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                if (attempt == 1)
                {
                    return await _httpClient.PostAsync(requestPath, content);
                }

                var originalBody = await content.ReadAsStringAsync();
                using var retryContent = new StringContent(originalBody, Encoding.UTF8);
                retryContent.Headers.ContentType =
                    new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

                return await _httpClient.PostAsync(requestPath, retryContent);
            }
            catch (TaskCanceledException ex)
            {
                lastException = ex;
            }
            catch (HttpRequestException ex)
            {
                lastException = ex;
            }

            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        throw new InvalidOperationException(
            $"Embedding request to '{_httpClient.BaseAddress}{requestPath}' did not complete within {_httpClient.Timeout.TotalSeconds:0} seconds. Check network access, proxy/VPN, firewall, and the embedding provider configuration.",
            lastException);
    }
}
