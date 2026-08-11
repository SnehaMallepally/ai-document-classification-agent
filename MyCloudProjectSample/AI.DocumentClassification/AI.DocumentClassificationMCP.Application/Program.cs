using Agent;
using Agent.Similarity;
using Classifier.Embeddings;
using Classifier.Interfaces;
using Classifier.Persistence;
using Classifier.Persistence.Repositories;
using Classifier.PreProcessing;
using Classifier.Services;
using Classifier.Tools;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Azure.Core;
using Azure.Identity;

var builder = WebApplication.CreateBuilder(args);

// Logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

// Services
builder.Services.AddDbContext<ClassifierDbContext>(options =>
{
    var connectionString =
        builder.Configuration.GetConnectionString("DefaultConnection") ??
        builder.Configuration["DefaultConnection"] ??
        Environment.GetEnvironmentVariable("SQLCONNSTR_DefaultConnection") ??
        Environment.GetEnvironmentVariable("DefaultConnection") ??
        Environment.GetEnvironmentVariable("DB_CONNECTION");

    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "Database connection string is required. Set ConnectionStrings:DefaultConnection, SQLCONNSTR_DefaultConnection, or DB_CONNECTION.");
    }

    options.UseSqlServer(connectionString);
});
builder.Services.AddScoped<IEmbeddingRepository, SqlEmbeddingRepository>();
builder.Services.AddSingleton<ISimilarityMetric, CosineSimilarityMetric>();
builder.Services.AddSingleton<AgentSimilarityMatcher>();
builder.Services.AddSingleton<IDocumentPreprocessor, ExternalDocumentPreprocessor>();
var hasManagedIdentityEndpoint =
    !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("IDENTITY_ENDPOINT")) ||
    !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MSI_ENDPOINT"));

builder.Services.AddSingleton<TokenCredential>(new DefaultAzureCredential(
    new DefaultAzureCredentialOptions
    {
        ExcludeManagedIdentityCredential = !hasManagedIdentityEndpoint
    }));
builder.Services.AddSingleton<IBlobDocumentService, BlobDocumentService>();
builder.Services.AddSingleton<IEmbeddingGenerator>(_ =>
{
    var azureEndpoint =
        builder.Configuration["AzureOpenAI:Endpoint"] ??
        Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT");
    var useAzureOpenAI = !string.IsNullOrWhiteSpace(azureEndpoint);

    var options = new EmbeddingGeneratorOptions
    {
        Provider =
            builder.Configuration["Embedding:Provider"] ??
            (useAzureOpenAI ? "AzureOpenAI" : "OpenAI"),
        ApiKey =
            builder.Configuration["AzureOpenAI:ApiKey"] ??
            builder.Configuration["OpenAI:ApiKey"] ??
            Environment.GetEnvironmentVariable("AZURE_OPENAI_API_KEY") ??
            Environment.GetEnvironmentVariable("OPENAI_API_KEY"),
        Endpoint = azureEndpoint,
        Model =
            builder.Configuration["OpenAI:EmbeddingModel"] ??
            Environment.GetEnvironmentVariable("OPENAI_EMBEDDING_MODEL") ??
            "text-embedding-3-large",
        DeploymentName =
            builder.Configuration["AzureOpenAI:DeploymentName"] ??
            Environment.GetEnvironmentVariable("AZURE_OPENAI_EMBEDDING_DEPLOYMENT"),
        ApiVersion =
            builder.Configuration["AzureOpenAI:ApiVersion"] ??
            Environment.GetEnvironmentVariable("AZURE_OPENAI_API_VERSION") ??
            "2024-02-01",
        TimeoutSeconds = int.TryParse(
            builder.Configuration["Embedding:TimeoutSeconds"] ??
            Environment.GetEnvironmentVariable("EMBEDDING_TIMEOUT_SECONDS"),
            out var timeoutSeconds)
            ? timeoutSeconds
            : 30
    };

    return new OpenAiEmbeddingGenerator(options);
});

// Tool classes have constructor dependencies on each other, so they must be
// resolvable from the container. Without this the MCP server starts but every
// tool call fails to construct its target.
builder.Services.AddScoped<Classifier.Tools.PreprocessTool>();
builder.Services.AddScoped<Classifier.Tools.EmbeddingGenerationTool>();
builder.Services.AddScoped<Classifier.Tools.CentroidCalculationTool>();
builder.Services.AddScoped<Classifier.Tools.SimilarityCheckTool>();
builder.Services.AddScoped<Classifier.Tools.ClassifyDocumentTool>();
builder.Services.AddScoped<Classifier.Tools.ClassifyTextTool>();
builder.Services.AddScoped<Classifier.Tools.ClassifyAndAddDocumentTool>();
builder.Services.AddScoped<Classifier.Tools.SemanticDocumentSearchTool>();
builder.Services.AddScoped<Classifier.Tools.BulkTrainingTool>();
builder.Services.AddScoped<AI.DocumentClassification.McpTools.Tools.UploadDocumentsTool>();
builder.Services.AddScoped<Classifier.Tools.ReadClassDocumentsTool>();
builder.Services.AddSingleton<IBlobDocumentService, BlobDocumentService>();

// Register MCP Server
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithTools<Classifier.Tools.PreprocessTool>()
    .WithTools<Classifier.Tools.EmbeddingGenerationTool>()
    .WithTools<Classifier.Tools.CentroidCalculationTool>()
    .WithTools<Classifier.Tools.SimilarityCheckTool>()
    .WithTools<Classifier.Tools.ClassifyDocumentTool>()
    .WithTools<Classifier.Tools.ClassifyTextTool>()
    .WithTools<Classifier.Tools.SemanticDocumentSearchTool>()
    .WithTools<Classifier.Tools.ClassifyAndAddDocumentTool>()
    .WithTools<Classifier.Tools.BulkTrainingTool>()
    .WithTools<AI.DocumentClassification.McpTools.Tools.UploadDocumentsTool>()
    .WithTools<Classifier.Tools.ReadClassDocumentsTool>();    

var app = builder.Build();

// Verify configuration and connectivity before serving requests, so a missing
// connection string or API key surfaces here instead of mid-conversation.
using (var scope = app.Services.CreateScope())
{
    Console.WriteLine("Connecting to database...");
    var db = scope.ServiceProvider.GetRequiredService<ClassifierDbContext>();
    await db.Database.MigrateAsync();
    Console.WriteLine("Database OK, migrations applied.");

    scope.ServiceProvider.GetRequiredService<Classifier.Embeddings.IEmbeddingGenerator>();
    Console.WriteLine("Embedding generator OK.");
}
app.MapMcp();
var endpointDataSource = app.Services.GetRequiredService<EndpointDataSource>();

Console.WriteLine("Registered endpoints:");

foreach (var endpoint in endpointDataSource.Endpoints)
{
    Console.WriteLine(endpoint.DisplayName);
}
app.Run();
