using ModelContextProtocol.Server;
using System.ComponentModel;
using System.IO;

namespace AI.DocumentClassification.McpTools.Tools;

/// <summary>
/// Uploads supported documents from a local file or directory.
/// </summary>
[McpServerToolType]
public class UploadDocumentsTool
{
    /// <summary>
    /// Returns all supported document paths from the specified location.
    /// </summary>
    /// <param name="path">The file or directory path.</param>
    /// <returns>A list of supported document paths.</returns>
    [McpServerTool, Description("Reads all supported documents from a local folder.")]
    public static List<string> UploadDocuments(string path)

    {
        if (Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            path = uri.LocalPath;
        }

        if (Directory.Exists(path))
        {
            return Directory
                .EnumerateFiles(path, "*.*", SearchOption.AllDirectories)
                .Where(IsSupportedFile)
                .ToList();
        }

        if (File.Exists(path))
        {
            if (IsSupportedFile(path))
                return new List<string> { path };

            throw new InvalidOperationException("Unsupported file type.");
        }

        throw new FileNotFoundException($"Path not found: {path}");
    }

    /// <summary>
    /// Checks whether the file type is supported.
    /// </summary>
    /// <param name="file">The file path.</param>
    /// <returns>True if the file extension is supported; otherwise, false.</returns>
    private static bool IsSupportedFile(string file)
    {
        var ext = Path.GetExtension(file).ToLowerInvariant();

        return ext is ".pdf"
            or ".docx"
            or ".txt"
            or ".jpg"
            or ".jpeg"
            or ".png";

    }
}
