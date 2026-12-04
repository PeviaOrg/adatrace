using System.Text.Encodings.Web;
using System.Text.Json;

namespace AdaTrace.Tools;

/// <summary>Tool results as JSON: what the MCP server returns and what <c>adatrace &lt;tool&gt; --json</c> prints.</summary>
public static class ToolJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>A failed call, e.g. an unknown id: an error message rather than a crash.</summary>
    public static string Error(string message) => JsonSerializer.Serialize(new { error = message }, Options);
}
