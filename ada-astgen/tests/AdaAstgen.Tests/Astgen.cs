using System.Text.Json;

namespace AdaAstgen.Tests;

/// <summary>Runs the ada-astgen CLI in-process and reads what it wrote.</summary>
internal sealed record AstgenRun(int ExitCode, string Stdout, string Stderr, string OutputDir)
{
    public static AstgenRun Execute(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = Cli.Run(args, stdout, stderr);
        var outIndex = Array.IndexOf(args, "-o");
        var outputDir = outIndex >= 0 && outIndex + 1 < args.Length ? args[outIndex + 1] : "";
        return new AstgenRun(exitCode, stdout.ToString(), stderr.ToString(), outputDir);
    }

    public byte[] ReadBytes(string relativePath) => File.ReadAllBytes(Path.Combine(OutputDir, relativePath));

    public JsonDocument ReadJson(string relativePath) => Json.Parse(ReadBytes(relativePath));
}

internal static class Json
{
    // ASTs nest deeply (one level per tree level, plus the children arrays). JsonDocument doesn't recurse.
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 1_000_000 };

    public static JsonDocument Parse(byte[] utf8) => JsonDocument.Parse(utf8, Options);

    /// <summary>All nodes of an AST file's tree in pre-order, without recursion.</summary>
    public static IEnumerable<JsonElement> Nodes(JsonDocument astFile)
    {
        var pending = new Stack<JsonElement>();
        pending.Push(astFile.RootElement.GetProperty("root"));
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            var children = node.GetProperty("children");
            for (var i = children.GetArrayLength() - 1; i >= 0; i--) pending.Push(children[i]);
        }
    }

    public static int Line(this JsonElement node, string position) => node.GetProperty(position).GetProperty("line").GetInt32();
    public static int Col(this JsonElement node, string position) => node.GetProperty(position).GetProperty("col").GetInt32();
    public static int Byte(this JsonElement node, string position) => node.GetProperty(position).GetProperty("byte").GetInt32();
    public static string Kind(this JsonElement node) => node.GetProperty("kind").GetString()!;
    public static string Id(this JsonElement node) => node.GetProperty("id").GetString()!;
    public static string? Text(this JsonElement node) => node.TryGetProperty("text", out var t) ? t.GetString() : null;
    public static bool IsLeaf(this JsonElement node) => node.GetProperty("children").GetArrayLength() == 0;
    public static bool Flag(this JsonElement node, string name) => node.TryGetProperty(name, out var f) && f.GetBoolean();
}
