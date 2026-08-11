using Agent;
using Agent.Similarity;
using Classifier.Embeddings;
using Classifier.Persistence;
using Classifier.Persistence.Repositories;
using Classifier.PreProcessing;
using Classifier.Tools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyCloudProject.Common;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace MyExperiment
{
    /// <summary>
    /// This class implements the ML experiment that will run in the cloud. This is refactored code from my SE project.
    /// The classification logic is reused from the MCP server project so that both
    /// the local agent path and the cloud path behave identically.
    /// </summary>
    public class Experiment : IExperiment
    {
        private IStorageProvider storageProvider;

        private ILogger logger;

        private MyConfig config;

        public Experiment(IConfigurationSection configSection, IStorageProvider storageProvider, ILogger log)
        {
            this.storageProvider = storageProvider;
            this.logger = log;

            config = new MyConfig();
            configSection.Bind(config);
        }

        /// <summary>
        /// Classifies the supplied document and returns the experiment result.
        /// </summary>
        /// <param name="inputData">Local path or Blob URL of the document to classify.</param>
        /// <returns>
        /// The result containing the predicted class, the most similar document within
        /// that class, all class scores and the timing of the run.
        /// </returns>
        public async Task<IExperimentResult> RunAsync(string inputData)
        {
            if (string.IsNullOrWhiteSpace(inputData))
            {
                throw new ArgumentException("Input file path is required.", nameof(inputData));
            }

            string experimentId = Guid.NewGuid().ToString("N");
            ExperimentResult res = new ExperimentResult(this.config.GroupId, experimentId)
            {
                ExperimentId = experimentId,
                Name = "AI Document Classification",
                Description = "Classifies an input document using stored class centroids.",
                InputFileUrl = inputData
            };

            res.StartTimeUtc = DateTime.UtcNow;

            try
            {
                string localFile = inputData;

                if (IsBlobUrl(inputData))
                {
                    logger?.LogInformation("Downloading input document from Blob Storage...");

                    localFile = await storageProvider.DownloadInputAsync(inputData);
                }

                if (!System.IO.File.Exists(localFile))
                {
                    throw new System.IO.FileNotFoundException(
                        "Input document was not found.",
                        localFile);
                }

                logger?.LogInformation(
                    "Starting document classification for {InputFile}",
                    localFile);

                await using var dbContext = CreateDbContext();
                var classifier = CreateClassifier(dbContext);

                var classification =
                    await classifier.ClassifyDocumentAsync(localFile);

                res.PredictedClass = classification.PredictedClass;
                res.Score = classification.Score;
                res.Accuracy = (float)classification.Score;
                res.BestMatchingDocument = classification.BestMatchingDocument ?? "None";
                res.MatchesJson = JsonSerializer.Serialize(classification.Matches);
                res.Description =
                    $"Predicted class '{classification.PredictedClass}' (score {classification.Score:F3}); " +
                    $"best document '{classification.BestMatchingDocument ?? "None"}' " +
                    $"(score {classification.BestDocumentScore:F3}). {classification.Message}";

                logger?.LogInformation(res.Description);
            }
            catch (Exception ex)
            {
                // A failed run should still produce a result row rather than crashing
                // the queue listener.
                logger?.LogError(ex, "Experiment failed.");
                res.Description = $"Experiment failed: {ex.Message}";
            }

            res.EndTimeUtc = DateTime.UtcNow;
            res.Duration = res.EndTimeUtc.Value - res.StartTimeUtc.Value;
            res.DurationSec = (long)res.Duration.TotalSeconds;

            return res;
        }

        private ClassifierDbContext CreateDbContext()
        {
            var dbOptions = new DbContextOptionsBuilder<ClassifierDbContext>()
                .UseSqlServer(GetDatabaseConnectionString())
                .Options;

            return new ClassifierDbContext(dbOptions);
        }

        private ClassifyDocumentTool CreateClassifier(ClassifierDbContext dbContext)
        {
            var repository = new SqlEmbeddingRepository(dbContext);
            var similarityMetric = new CosineSimilarityMetric();
            var matcher = new AgentSimilarityMatcher(similarityMetric);
            var embeddingGenerator = new OpenAiEmbeddingGenerator(CreateEmbeddingOptions());

            var similarityTool = new SimilarityCheckTool(
                matcher,
                repository,
                embeddingGenerator,
                NullLogger<SimilarityCheckTool>.Instance);

            return new ClassifyDocumentTool(
                new ExternalDocumentPreprocessor(
                    NullLogger<ExternalDocumentPreprocessor>.Instance,
                    NullLoggerFactory.Instance),
                embeddingGenerator,
                similarityTool,
                repository,
                similarityMetric,
                NullLogger<ClassifyDocumentTool>.Instance);
        }

        private string GetDatabaseConnectionString()
        {
            var connectionString =
                Environment.GetEnvironmentVariable("SQLCONNSTR_DefaultConnection") ??
                Environment.GetEnvironmentVariable("DefaultConnection") ??
                Environment.GetEnvironmentVariable("DB_CONNECTION");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Database connection string is required. Set SQLCONNSTR_DefaultConnection, DefaultConnection, or DB_CONNECTION.");
            }

            return connectionString;
        }

        private EmbeddingGeneratorOptions CreateEmbeddingOptions()
        {
            var azureEndpoint = Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT");
            var useAzureOpenAI = !string.IsNullOrWhiteSpace(azureEndpoint);

            return new EmbeddingGeneratorOptions
            {
                Provider = Environment.GetEnvironmentVariable("EMBEDDING_PROVIDER")
                    ?? (useAzureOpenAI ? "AzureOpenAI" : "OpenAI"),
                ApiKey = Environment.GetEnvironmentVariable("AZURE_OPENAI_API_KEY")
                    ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY"),
                Endpoint = azureEndpoint,
                Model = Environment.GetEnvironmentVariable("OPENAI_EMBEDDING_MODEL")
                    ?? "text-embedding-3-large",
                DeploymentName = Environment.GetEnvironmentVariable("AZURE_OPENAI_EMBEDDING_DEPLOYMENT"),
                ApiVersion = Environment.GetEnvironmentVariable("AZURE_OPENAI_API_VERSION")
                    ?? "2024-02-01",
                TimeoutSeconds = int.TryParse(
                    Environment.GetEnvironmentVariable("EMBEDDING_TIMEOUT_SECONDS"),
                    out var timeoutSeconds)
                    ? timeoutSeconds
                    : 30
            };
        }

        private static bool IsBlobUrl(string input)
        {
            if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
                return false;

            return (uri.Scheme == Uri.UriSchemeHttps ||
                    uri.Scheme == Uri.UriSchemeHttp)
                   && uri.Host.Contains("blob.core.windows.net",
                       StringComparison.OrdinalIgnoreCase);
        }

    }

}