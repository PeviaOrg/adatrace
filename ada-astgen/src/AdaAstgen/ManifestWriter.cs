using System.Reflection;
using AdaAstgen.Parsing;

namespace AdaAstgen;

/// <summary>Writes manifest.json (docs/schema/ast-v1.md): versions, the file list in ordinal path order, and totals.</summary>
internal static class ManifestWriter
{
    public const string FileName = "manifest.json";

    public static void Write(IReadOnlyList<FileSummary> files, int grammarAbi, Stream output)
    {
        var json = new JsonOutput(output);
        json.Raw("{\n")
            .Raw("  \"schemaVersion\": ").Number(AstFileWriter.SchemaVersion).Raw(",\n")
            .Raw("  \"tool\": {\"name\": ").String(ToolInfo.Name).Raw(", \"version\": ").String(ToolInfo.Version).Raw("},\n")
            .Raw("  \"parser\": {\"treeSitter\": ").String(ParserVersions.TreeSitter)
            .Raw(", \"treeSitterDotNet\": ").String(ParserVersions.TreeSitterDotNet)
            .Raw(", \"grammar\": ").String(ParserVersions.Grammar)
            .Raw(", \"grammarCommit\": ").String(ParserVersions.GrammarCommit)
            .Raw(", \"grammarAbi\": ").Number(grammarAbi).Raw("},\n");

        json.Raw(files.Count == 0 ? "  \"files\": [],\n" : "  \"files\": [\n");
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            json.Raw("    {\"path\": ").String(file.Path)
                .Raw(", \"ast\": ").String(file.AstPath)
                .Raw(", \"sha256\": ").String(file.Sha256)
                .Raw(", \"lineCount\": ").Number(file.LineCount)
                .Raw(", \"nodeCount\": ").Number(file.NodeCount)
                .Raw(", \"errorCount\": ").Number(file.ErrorCount)
                .Raw(", \"missingCount\": ").Number(file.MissingCount)
                .Raw(i == files.Count - 1 ? "}\n  ],\n" : "},\n");
        }

        json.Raw("  \"totals\": {\"files\": ").Number(files.Count)
            .Raw(", \"filesWithErrors\": ").Number(files.Count(f => f.HasErrors))
            .Raw(", \"errorCount\": ").Number(files.Sum(f => f.ErrorCount))
            .Raw(", \"missingCount\": ").Number(files.Sum(f => f.MissingCount))
            .Raw("}\n}\n")
            .Flush();
    }
}

/// <summary>Name and version of this tool, from the assembly (Version in AdaAstgen.csproj).</summary>
public static class ToolInfo
{
    public const string Name = "ada-astgen";

    public static string Version { get; } =
        typeof(ToolInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? throw new InvalidOperationException("ada-astgen assembly has no informational version.");
}
