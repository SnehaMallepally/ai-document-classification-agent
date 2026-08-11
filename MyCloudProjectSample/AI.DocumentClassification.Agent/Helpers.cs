using Microsoft.Agents.AI;

namespace AI.DocumentClassification.Agent;

public static class Helpers
{
    /// <summary>
    /// Reads the agent configuration from environment variables.
    /// </summary>
    /// <param name="apiKey">OpenAI API key used for the chat model.</param>
    /// <param name="modelName">Chat model name.</param>
    /// <param name="mcpEndpoint">Base address of the MCP server.</param>
    public static void GetConfigurations(
        out string? apiKey,
        out string modelName,
        out string mcpEndpoint)
    {
        apiKey =
            Environment.GetEnvironmentVariable("OPENAI_API_KEY");

        modelName =
            Environment.GetEnvironmentVariable("OPENAI_CHAT_MODEL")
            ?? "gpt-4o-mini";

        mcpEndpoint =
            Environment.GetEnvironmentVariable("MCP_ENDPOINT")
            ?? "https://localhost:7290/";
    }

    public static async Task RunConversationLoopAsync(
        AIAgent agent)
    {
        AgentSession session =
            await agent.CreateSessionAsync();

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("AI Document Classification Agent");
        Console.WriteLine("Type 'exit' to quit.");
        Console.WriteLine("========================================");
        Console.WriteLine();

        while (true)
        {
            Console.Write("You: ");

            string input =
                Console.ReadLine() ?? "";

            if (string.IsNullOrWhiteSpace(input) ||
                input.Equals("exit",
                    StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Session ended.");
                break;
            }

            var response =
                await agent.RunAsync(input, session);

            Console.WriteLine();
            Console.WriteLine($"Agent: {response}");
            Console.WriteLine();
        }
    }

    /// <summary>
    /// Loads the agent instructions from the file copied next to the executable.
    /// </summary>
    public static async Task<string> LoadInstructionsAsync()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "instructions.md");

        if (!File.Exists(file))
            throw new FileNotFoundException(
                "instructions.md was not found next to the agent executable.", file);

        return await File.ReadAllTextAsync(file);
    }
}