using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using OpenAI;

namespace AI.DocumentClassification.Agent
{
    internal class Program
    {
        public static async Task Main(string[] args)
        {
            Helpers.GetConfigurations(
                out var apiKey,
                out var modelName,
                out var mcpEndpoint);

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException(
                    "OpenAI API key is required. Set the OPENAI_API_KEY environment variable.");
            }

            Console.WriteLine($"Connecting to MCP server at {mcpEndpoint} ...");

            // Connect to the MCP Server that hosts the document classification tools.
            await using var mcpClient =
                await McpClient.CreateAsync(
                    new HttpClientTransport(new()
                    {
                        Name = "DocumentClassificationTools",
                        Endpoint = new Uri(mcpEndpoint)
                    }));

            var tools = await mcpClient.ListToolsAsync();

            Console.WriteLine($"Discovered {tools.Count} tool(s):");
            foreach (var tool in tools)
            {
                Console.WriteLine($"  - {tool.Name}");
            }

            // Chat model. The MCP server generates embeddings separately; this
            // key is only used for the conversational model.
            IChatClient chatClient =
                new OpenAIClient(apiKey)
                    .GetChatClient(modelName)
                    .AsIChatClient();

            string instructions = await Helpers.LoadInstructionsAsync();

            AIAgent agent = chatClient.AsAIAgent(
                instructions: instructions,
                tools: tools.ToArray());

            await Helpers.RunConversationLoopAsync(agent);
        }
    }
}