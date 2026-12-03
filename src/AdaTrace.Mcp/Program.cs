using AdaTrace.Mcp;
using AdaTrace.Search;
using AdaTrace.Store;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// adatrace-mcp --project <dir>
//   An MCP server on stdio. Builds <dir>/store from <dir>/generated if it's missing or stale, opens it read-only,
//   and serves the AdaTrace tools (docs/tools.md). Everything but the protocol goes to stderr.
if (args is not ["--project", var project])
{
    Console.Error.WriteLine("usage: adatrace-mcp --project <dir>   (e.g. data/tokeneer)");
    return 2;
}

var (db, _) = StoreManager.OpenCurrent(Path.GetFullPath(project), m => Console.Error.WriteLine($"adatrace-mcp: {m}"));
var builder = Host.CreateApplicationBuilder();
builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddSingleton(new ToolHost(db, new Embedder(EmbeddingModels.BgeSmall())));
builder.Services.AddMcpServer().WithStdioServerTransport().WithToolsFromAssembly();
await builder.Build().RunAsync();
return 0;
