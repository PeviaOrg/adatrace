using System.Text.Json;

namespace AdaTrace.Search;

/// <summary>One searchable node and the text its vector is made from.</summary>
public sealed record EmbeddingText(string Id, string Label, string Text);

/// <summary>
/// The text embedded for each node. Code is embedded through its AI summary (measured better than its comments;
/// models/bge-small-en-v1.5/README.md); documents through their own words. Nodes with no text are skipped.
/// </summary>
public static class EmbeddingTexts
{
    public static IReadOnlyList<EmbeddingText> Build(string codeGraphPath, string traceGraphPath, string summariesPath, string processPath)
    {
        var items = new List<EmbeddingText>();
        var labels = Labels(codeGraphPath);
        using (var summaries = JsonDocument.Parse(File.ReadAllBytes(summariesPath)))
        {
            foreach (var s in summaries.RootElement.GetProperty("summaries").EnumerateArray())
            {
                var id = s.GetProperty("id").GetString()!;
                if (labels.TryGetValue(id, out var label)) items.Add(new EmbeddingText(id, label, s.GetProperty("summary").GetString()!));
            }
        }

        using var trace = JsonDocument.Parse(File.ReadAllBytes(traceGraphPath));
        using var process = JsonDocument.Parse(File.ReadAllBytes(processPath));
        foreach (var node in trace.RootElement.GetProperty("nodes").EnumerateArray().Concat(process.RootElement.GetProperty("nodes").EnumerateArray()))
        {
            var label = node.GetProperty("label").GetString()!;
            var p = node.GetProperty("props");
            string Prop(string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
            var text = label switch
            {
                "Requirement" => Join(Prop("title"), Prop("text")),
                "SpecUnit" or "DesignUnit" => Join(Prop("section"), Prop("description")),
                "SystemTest" => Join(Prop("name"), Prop("purpose")),
                "ProblemReport" => Join(Prop("title"), Prop("text")),
                _ => "",
            };
            if (text.Length > 0) items.Add(new EmbeddingText(node.GetProperty("id").GetString()!, label, text));
        }
        return items.OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
    }

    private static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : $"{a}. {b}";

    private static Dictionary<string, string> Labels(string codeGraphPath)
    {
        using var graph = JsonDocument.Parse(File.ReadAllBytes(codeGraphPath));
        return graph.RootElement.GetProperty("nodes").EnumerateArray()
            .ToDictionary(n => n.GetProperty("id").GetString()!, n => n.GetProperty("label").GetString()!, StringComparer.Ordinal);
    }
}
