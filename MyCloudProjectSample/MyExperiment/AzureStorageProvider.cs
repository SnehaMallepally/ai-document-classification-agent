using Azure;
using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MyCloudProject.Common;
using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MyExperiment
{
    public class AzureStorageProvider : IStorageProvider
    {
        private MyConfig _config;
        private readonly QueueClient _queueClient;
        private readonly BlobContainerClient _trainingContainerClient;
        private readonly BlobContainerClient _resultContainerClient;
        private readonly TableClient _resultTableClient;
        private readonly ILogger? _logger;

        public AzureStorageProvider(IConfigurationSection configSection, ILogger? logger = null)
        {
            _logger = logger;
            _config = new MyConfig();
            configSection.Bind(_config);

            if (string.IsNullOrWhiteSpace(_config.StorageConnectionString))
            {
                throw new InvalidOperationException("MyConfig:StorageConnectionString is required.");
            }

            if (string.IsNullOrWhiteSpace(_config.Queue))
            {
                throw new InvalidOperationException("MyConfig:Queue is required.");
            }

            if (string.IsNullOrWhiteSpace(_config.TrainingContainer))
            {
                throw new InvalidOperationException("MyConfig:TrainingContainer is required.");
            }

            if (string.IsNullOrWhiteSpace(_config.ResultContainer))
            {
                throw new InvalidOperationException("MyConfig:ResultContainer is required.");
            }

            if (string.IsNullOrWhiteSpace(_config.ResultTable))
            {
                throw new InvalidOperationException("MyConfig:ResultTable is required.");
            }

            _queueClient = new QueueClient(_config.StorageConnectionString, _config.Queue);
            _trainingContainerClient = new BlobContainerClient(_config.StorageConnectionString, _config.TrainingContainer);
            _resultContainerClient = new BlobContainerClient(_config.StorageConnectionString, _config.ResultContainer);
            _resultTableClient = new TableClient(_config.StorageConnectionString, _config.ResultTable);

            _logger?.LogInformation(
                "Azure Storage configured. Queue: {Queue}, training container: {TrainingContainer}, result container: {ResultContainer}, result table: {ResultTable}",
                _config.Queue,
                _config.TrainingContainer,
                _config.ResultContainer,
                _config.ResultTable);
        }

        public async Task CommitRequestAsync(IExerimentRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (string.IsNullOrWhiteSpace(request.MessageId) ||
                string.IsNullOrWhiteSpace(request.MessageReceipt))
            {
                throw new InvalidOperationException("Queue message id and receipt are required to commit the request.");
            }

            await _queueClient.DeleteMessageAsync(request.MessageId, request.MessageReceipt);
        }

        public async Task<string> DownloadInputAsync(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                throw new ArgumentException("Input file name is required.", nameof(fileName));
            }

            _logger?.LogInformation("DownloadInputAsync input: {Input}", fileName);

            var blobName = GetBlobName(fileName);

            _logger?.LogInformation("Resolved blob name: {BlobName}", blobName);

            var blobClient = _trainingContainerClient.GetBlobClient(blobName);

            var localPath = Path.Combine(
                Path.GetTempPath(),
                "mycloudproject-input",
                $"{Guid.NewGuid():N}-{Path.GetFileName(blobName)}");

            Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);

            await blobClient.DownloadToAsync(localPath);

            return localPath;

        }

        public IExerimentRequest ReceiveExperimentRequestAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();

            QueueMessage[] messages = _queueClient.ReceiveMessages(
                maxMessages: 1,
                visibilityTimeout: TimeSpan.FromMinutes(10),
                cancellationToken: token);

            if (messages.Length == 0)
            {
                return null;
            }

            var message = messages[0];

            string messageText = message.MessageText;

            // Decode Base64 queue messages if needed
            try
            {
                messageText = System.Text.Encoding.UTF8.GetString(
                    Convert.FromBase64String(message.MessageText));
            }
            catch
            {
                // Not Base64, keep the original text
            }

            _logger?.LogInformation("Queue message: {Message}", messageText);

            var request = DeserializeRequest(messageText);

            request.MessageId = message.MessageId;
            request.MessageReceipt = message.PopReceipt;

            if (string.IsNullOrWhiteSpace(request.ExperimentId))
            {
                request.ExperimentId = Guid.NewGuid().ToString("N");
            }

            return request;
        }


        public Task UploadExperimentResult(IExperimentResult result)
        {
            return UploadResultAsync(result?.ExperimentId ?? "experiment-result", result);
        }

        public async Task UploadResultAsync(string experimentName, IExperimentResult result)
        {
            if (result == null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            await _resultTableClient.CreateIfNotExistsAsync();
            await _resultContainerClient.CreateIfNotExistsAsync();

            var resultName = string.IsNullOrWhiteSpace(experimentName)
                ? result.ExperimentId
                : experimentName;

            if (string.IsNullOrWhiteSpace(resultName))
            {
                resultName = Guid.NewGuid().ToString("N");
            }

            await _resultTableClient.UpsertEntityAsync((ExperimentResult)result);

            var blobName = $"{resultName}-{result.ExperimentId ?? Guid.NewGuid().ToString("N")}.json";
            var resultBlob = _resultContainerClient.GetBlobClient(blobName);
            var json = JsonSerializer.Serialize(result, result.GetType(), new JsonSerializerOptions
            {
                WriteIndented = true
            });

            await resultBlob.UploadAsync(BinaryData.FromString(json), overwrite: true);
        }

        private static ExerimentRequestMessage DeserializeRequest(string messageText)
        {
            try
            {
                var request = JsonSerializer.Deserialize<ExerimentRequestMessage>(
                    messageText,
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                if (request != null && !string.IsNullOrWhiteSpace(request.InputFile))
                {
                    return request;
                }
            }
            catch (JsonException)
            {
                // A manually added queue message can be just the blob name.
            }

            return new ExerimentRequestMessage
            {
                InputFile = messageText,
                Name = "AI Document Classification",
                Description = "Classify a document from Azure Blob Storage."
            };
        }

        private static string GetBlobName(string fileName)
        {
            if (Uri.TryCreate(fileName, UriKind.Absolute, out var uri))
            {
                return string.Join(
                    '/',
                    uri.AbsolutePath.TrimStart('/').Split('/')[1..]);
            }

            return fileName;
        }
    }


}
