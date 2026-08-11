namespace Classifier.Interfaces;

public interface IBlobDocumentService
{
    Task<string> DownloadToTemporaryFileAsync(string blobUrl);
}