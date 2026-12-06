using System.Text.Json;
using AdaAstgen.Tests;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AdaTrace.Spec.Tests;

/// <summary>
/// adatrace-mcp end to end, through the MCP SDK's own client over stdio: the server is started on a copy of the
/// Tokeneer project with no store, builds one, and answers tool calls. This is how Claude Code talks to it.
/// </summary>
public sealed class McpServerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_server_builds_its_store_lists_its_tools_and_answers()
    {
        using var dir = new TempDirectory();
        var project = Path.Combine(dir.Path, "tokeneer");
        var generated = Directory.CreateDirectory(Path.Combine(project, "generated")).FullName;
        foreach (var file in new[] { "code.graph.json", "trace.json", "process.json", "summaries.json", "embeddings.json" })
            File.Copy(Path.Combine(RepoPaths.Root, "data", "tokeneer", "generated", file), Path.Combine(generated, file));

        // The server binary next to the tests' own configuration (Debug or Release).
        var configuration = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)).Parent!.Name;
        var server = Path.Combine(RepoPaths.Root, "src", "AdaTrace.Mcp", "bin", configuration, "net10.0", "adatrace-mcp.dll");
        Assert.True(File.Exists(server), $"build the solution first: {server}");

        await using (var client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
                     {
                         Name = "adatrace", Command = "dotnet", Arguments = [server, "--project", project],
                     }), cancellationToken: Ct))
        {
            var tools = (await client.ListToolsAsync(cancellationToken: Ct)).Select(t => t.Name).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(["classify_packages", "cypher", "data_flow", "impact_of_commit", "overview", "review_integrity",
                "search", "similar_reports", "trace_gaps", "trace_requirement", "unqualified_evidence"], tools);

            var integrity = await Call(client, "review_integrity", []);
            Assert.Equal(TokeneerPlanted.Expected(Generate.DefectKinds.StaleReview)["review"][0],
                integrity.GetProperty("stale")[0].GetProperty("review").GetString());

            var error = await Call(client, "trace_requirement", new() { ["id"] = "req:NOPE" });
            Assert.Contains("no requirement", error.GetProperty("error").GetString(), StringComparison.Ordinal);

            var write = await Call(client, "cypher", new() { ["query"] = "CREATE (:Requirement {id: 'x'})" });
            Assert.True(write.TryGetProperty("error", out _), "the store is opened read-only");
        }

        Assert.True(File.Exists(Path.Combine(project, "store.cl")));
        Assert.True(File.Exists(Path.Combine(project, "store.cl.sha256")));
    }

    private static async Task<JsonElement> Call(McpClient client, string tool, Dictionary<string, object?> args)
    {
        var result = await client.CallToolAsync(tool, args, cancellationToken: Ct);
        return JsonDocument.Parse(result.Content.OfType<TextContentBlock>().Single().Text).RootElement.Clone();
    }
}
