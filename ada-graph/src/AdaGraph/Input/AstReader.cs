using System.Text.Json;

namespace AdaGraph.Input;

/// <summary>
/// Reads an ada-astgen output directory (docs/schema/ast-v1.md). This is a boundary, so it fails loudly:
/// a missing file, an unknown schemaVersion or a node without a required field throws AstFormatException
/// naming the file. The file list comes from manifest.json, never from listing the directory (stale files
/// from earlier runs may be there).
/// </summary>
public static class AstReader
{
    /// <summary>The only AST and manifest version this reader understands.</summary>
    public const int SupportedSchemaVersion = 1;

    // JsonDocument parses without recursion, so deep trees need only a high depth limit, not a big stack.
    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = 1_000_000 };

    public static AstRun Read(string outputDir)
    {
        var manifestPath = Path.Combine(outputDir, "manifest.json");
        if (!File.Exists(manifestPath)) throw new AstFormatException($"{manifestPath} not found: not an ada-astgen output directory");

        var manifest = ReadManifest(manifestPath);
        var files = manifest.Files.Select(entry => ReadAstFile(Path.Combine(outputDir, entry.Ast), entry)).ToList();
        return new AstRun(manifest, files);
    }

    private static AstManifest ReadManifest(string path)
    {
        using var document = Parse(path);
        var root = document.RootElement;
        CheckSchemaVersion(root, path);

        var tool = Required(root, "tool", path);
        var parser = Required(root, "parser", path);
        var entries = Required(root, "files", path).EnumerateArray()
            .Select(f => new ManifestEntry(
                RequiredString(f, "path", path),
                RequiredString(f, "ast", path),
                RequiredString(f, "sha256", path),
                RequiredInt(f, "nodeCount", path)))
            .ToList();
        return new AstManifest(RequiredString(tool, "version", path), RequiredString(parser, "grammarCommit", path), entries);
    }

    private static AstFile ReadAstFile(string path, ManifestEntry entry)
    {
        if (!File.Exists(path)) throw new AstFormatException($"{path} is listed in manifest.json but not found");

        using var document = Parse(path);
        var root = document.RootElement;
        CheckSchemaVersion(root, path);

        var file = new AstFile(
            RequiredString(root, "path", path),
            RequiredString(root, "encoding", path),
            RequiredString(root, "sha256", path),
            RequiredInt(root, "lineCount", path),
            RequiredInt(root, "nodeCount", path),
            RequiredInt(root, "errorCount", path),
            RequiredInt(root, "missingCount", path));
        if (file.Path != entry.Path)
            throw new AstFormatException($"{path}: path '{file.Path}' differs from the manifest's '{entry.Path}'");

        file.Root = BuildTree(file, Required(root, "root", path), path);
        return file;
    }

    /// <summary>Builds the node tree with an explicit stack: ASTs can nest thousands of levels deep.</summary>
    private static AstNode BuildTree(AstFile file, JsonElement rootElement, string path)
    {
        var root = CreateNode(file, null, rootElement, path);
        var pending = new Stack<(AstNode Node, JsonElement Element)>();
        pending.Push((root, rootElement));
        while (pending.Count > 0)
        {
            var (node, element) = pending.Pop();
            foreach (var childElement in Required(element, "children", path).EnumerateArray())
            {
                var child = CreateNode(file, node, childElement, path);
                node.AddChild(child);
                pending.Push((child, childElement));
            }
        }
        return root;
    }

    private static AstNode CreateNode(AstFile file, AstNode? parent, JsonElement e, string path)
    {
        var field = Required(e, "field", path);
        return new AstNode(
            file,
            parent,
            RequiredString(e, "id", path),
            RequiredString(e, "kind", path),
            Required(e, "named", path).GetBoolean(),
            field.ValueKind == JsonValueKind.Null ? null : field.GetString(),
            Position(Required(e, "start", path), path),
            Position(Required(e, "end", path), path),
            e.TryGetProperty("text", out var text) ? text.GetString() : null,
            Flag(e, "isError"),
            Flag(e, "isMissing"));
    }

    private static AstPosition Position(JsonElement e, string path) =>
        new(RequiredInt(e, "line", path), RequiredInt(e, "col", path), RequiredInt(e, "byte", path));

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var value) && value.GetBoolean();

    private static void CheckSchemaVersion(JsonElement root, string path)
    {
        var version = RequiredInt(root, "schemaVersion", path);
        if (version != SupportedSchemaVersion)
            throw new AstFormatException(
                $"{path} has schemaVersion {version}; this ada-graph reads only schemaVersion {SupportedSchemaVersion}");
    }

    private static JsonDocument Parse(string path)
    {
        try
        {
            return JsonDocument.Parse(File.ReadAllBytes(path), DocumentOptions);
        }
        catch (JsonException e)
        {
            throw new AstFormatException($"{path} is not valid JSON: {e.Message}");
        }
    }

    private static JsonElement Required(JsonElement e, string name, string path) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value)
            ? value
            : throw new AstFormatException($"{path}: required field '{name}' is missing");

    private static string RequiredString(JsonElement e, string name, string path) =>
        Required(e, name, path) is { ValueKind: JsonValueKind.String } value
            ? value.GetString()!
            : throw new AstFormatException($"{path}: field '{name}' must be a string");

    private static int RequiredInt(JsonElement e, string name, string path) =>
        Required(e, name, path) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number)
            ? number
            : throw new AstFormatException($"{path}: field '{name}' must be an integer");
}
