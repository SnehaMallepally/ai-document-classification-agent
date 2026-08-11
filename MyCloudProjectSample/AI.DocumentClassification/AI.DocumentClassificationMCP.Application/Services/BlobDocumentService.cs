using Azure;
using Azure.Core;
using Azure.Storage.Blobs;
using Classifier.Interfaces;

namespace Classifier.Services;

public class BlobDocumentService : IBlobDocumentService
{
    private readonly TokenCredential _credential;

    public BlobDocumentService(TokenCredential credential)
    {
        _credential = credential;
    }

    public async Task<string> DownloadToTemporaryFileAsync(string blobUrl)
    {
        if (string.IsNullOrWhiteSpace(blobUrl))
        {
            throw new ArgumentException(
                "Blob URL is required.",
                nameof(blobUrl));
        }

        if (!Uri.TryCreate(
                blobUrl,
                UriKind.Absolute,
                out var uri))
        {
            throw new ArgumentException(
                "Invalid Blob Storage URL.",
                nameof(blobUrl));
        }

        if (!uri.Scheme.Equals(
                Uri.UriSchemeHttps,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Blob URL must use HTTPS.",
                nameof(blobUrl));
        }

        var fileName = Path.GetFileName(uri.LocalPath);

        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new InvalidOperationException(
                "Could not determine the file name from the Blob URL.");
        }

        var temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            "AI.DocumentClassification");

        Directory.CreateDirectory(temporaryDirectory);

        var localFilePath = Path.Combine(
            temporaryDirectory,
            $"{Guid.NewGuid():N}_{fileName}");

        // If the URL already carries a SAS token (sig=...), let the Blob SDK
        // authenticate with it directly. Otherwise fall back to Azure AD
        // (DefaultAzureCredential) so the same code path works for bare
        // blob URLs, as long as the caller's identity has been granted a
        // read role (e.g. "Storage Blob Data Reader") on the storage
        // account or container.
        var blobClient = HasSasToken(uri)
            ? new BlobClient(uri)
            : new BlobClient(uri, _credential);

        try
        {
            await blobClient.DownloadToAsync(localFilePath);
        }
        catch (RequestFailedException ex) when (ex.Status is 401 or 403)
        {
            throw new UnauthorizedAccessException(
                $"Access to blob '{uri}' was denied (HTTP {ex.Status}, {ex.ErrorCode}). " +
                "Either supply a read SAS URL, or grant the app's identity a read role " +
                "(e.g. 'Storage Blob Data Reader') on the storage account or container.",
                ex);
        }

        return localFilePath;
    }

    private static bool HasSasToken(Uri uri) =>
        !string.IsNullOrEmpty(uri.Query) &&
        uri.Query.Contains("sig=", StringComparison.OrdinalIgnoreCase);
}