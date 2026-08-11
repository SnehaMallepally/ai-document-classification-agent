# AI Document Classification (Team 404)

A .NET-based document/text classification system built on semantic
embeddings. Documents are embedded, clustered into classes, and matched via
a two-stage retrieval pipeline (class centroid → best matching document
within that class). Classification is exposed as a set of tools through the
**Model Context Protocol (MCP)**, consumed by a conversational agent.

## Architecture

```
┌─────────────────────────────┐        MCP (HTTP)        ┌──────────────────────────────────────┐
│  AI.DocumentClassification. │ ───────────────────────▶ │  AI.DocumentClassification /          │
│  Agent (console client)     │                           │  AI.DocumentClassificationMCP.        │
│                              │ ◀─────────────────────── │  Application (MCP server)             │
└─────────────────────────────┘        tool results       └──────────────────────────────────────┘
                                                                        │
                                                     ┌──────────────────┼───────────────────┐
                                                     ▼                  ▼                    ▼
                                            Azure SQL (embeddingdb)  Azure Blob Storage   Azure OpenAI / OpenAI
                                            (embeddings, centroids,  (training documents)  (embeddings)
                                             classes, documents)
```

- **`AI.DocumentClassification/AI.DocumentClassificationMCP.Application`** — the MCP server. Exposes classification, training, search and content tools over HTTP. Backed by Azure SQL (via EF Core) for embeddings/centroids and Azure Blob Storage for source documents.
- **`AI.DocumentClassification.Agent`** — a console agent that connects to the MCP server, discovers its tools, and drives the workflows described in [`instructions.md`](AI.DocumentClassification.Agent/instructions.md).
- **`MyCloudProject`**, **`MyCloudProject.Common`**, **`MyExperiment`** — the course-provided experiment scaffold (queue-triggered experiment runner), separate from the MCP-based classification system above.
- **`Documentation`** — experiment specification and exercise write-ups for the course.

## Prerequisites

- [.NET 9 SDK](https://dotnet.microsoft.com/download)
- An Azure SQL database (`embeddingdb`) reachable from your machine
- An Azure Storage account with a container for training documents
- An OpenAI or Azure OpenAI API key (for generating embeddings)
- [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) (`az login`), if you'll classify documents via bare Blob Storage URLs rather than SAS URLs — see [Authentication to Blob Storage](#authentication-to-blob-storage) below

## Configuration

The MCP server (`AI.DocumentClassification/AI.DocumentClassificationMCP.Application`) reads configuration from `appsettings.json`, `appsettings.Local.json` (not committed — see below), user secrets, or environment variables. At minimum, provide:

| Setting | Purpose | Example / env var fallback |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | Azure SQL connection string | `SQLCONNSTR_DefaultConnection`, `DB_CONNECTION` |
| `OpenAI:ApiKey` or `AzureOpenAI:ApiKey` | Embedding generation | `OPENAI_API_KEY`, `AZURE_OPENAI_API_KEY` |
| `AzureOpenAI:Endpoint` | Only if using Azure OpenAI instead of OpenAI | `AZURE_OPENAI_ENDPOINT` |
| `OpenAI:EmbeddingModel` | Defaults to `text-embedding-3-large` | `OPENAI_EMBEDDING_MODEL` |

> **Never commit real API keys or connection strings.** Use `appsettings.Local.json` (gitignored) or `dotnet user-secrets` for local development, and app settings / Key Vault for deployed environments.

## Running locally

**1. Start the MCP server**

```bash
cd AI.DocumentClassification/AI.DocumentClassificationMCP.Application
dotnet run --launch-profile https
```

On startup it applies pending EF Core migrations to `embeddingdb` and verifies the embedding generator is configured, then listens on `https://localhost:7290`.

**2. Start the agent**

```bash
cd AI.DocumentClassification.Agent
dotnet run
```

The agent connects to the MCP server, discovers its tools, and opens a prompt:

```
========================================
AI Document Classification Agent
Type 'exit' to quit.
========================================
You:
```

## Usage

The agent follows the workflows defined in [`instructions.md`](AI.DocumentClassification.Agent/instructions.md). Typical interactions:

```
You: train all classes in C:\Users\me\Documents\TrainingSet
You: classify C:\Users\me\Documents\invoice.pdf
You: classify this text: "Please approve my leave request for next week"
You: find documents about employee onboarding
You: what do the documents in the Travel class say about visas?
```

## Authentication to Blob Storage

`classify_document` accepts either a local file path or an Azure Blob Storage URL:

- **SAS URL** (`...?sp=r&st=...&se=...&sig=...`) — used directly, no further setup needed.
- **Bare blob URL** (no `sig=` query parameter) — authenticated via Azure AD using `DefaultAzureCredential`. This requires:
  1. Being signed in locally (`az login`), or running under a managed identity in Azure.
  2. That identity having a read role (e.g. **Storage Blob Data Reader**) on the storage account or container:
     ```bash
     az role assignment create \
       --assignee <your-identity> \
       --role "Storage Blob Data Reader" \
       --scope /subscriptions/<sub-id>/resourceGroups/<rg>/providers/Microsoft.Storage/storageAccounts/<account>
     ```

If access is denied, the tool raises a clear `UnauthorizedAccessException` explaining which of the two options is missing.

## Project structure

```
MyCloudProjectSample/
├── AI.DocumentClassification/
│   └── AI.DocumentClassificationMCP.Application/   # MCP server: tools, services, repositories
├── AI.DocumentClassification.Agent/                # Console agent + instructions.md
├── AI.DocumentClassification.LocalConsole/         # (scaffold, in progress)
├── MyCloudProject/                                 # Course experiment scaffold (entry point)
├── MyCloudProject.Common/                          # Shared interfaces for the experiment scaffold
├── MyExperiment/                                   # Experiment/storage provider implementation
└── Documentation/                                  # Experiment specification & exercises
```

## Known limitations

- The MCP server does not yet retry on transient Azure SQL failures (e.g. serverless-tier auto-resume, brief network blips). Consider enabling `EnableRetryOnFailure` on the `UseSqlServer` call if you see intermittent connection errors on startup or during tool calls.

## Team

Team 404 — Frankfurt University of Applied Sciences, Cloud Computing course.
