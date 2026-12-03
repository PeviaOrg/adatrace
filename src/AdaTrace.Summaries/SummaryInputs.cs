using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AdaTrace.Summaries;

/// <summary>One unit to summarize: its node id, the user prompt built for it, and the hash of everything sent.</summary>
public sealed record SummaryInput(string Id, string Prompt, string InputHash);

/// <summary>
/// Builds the prompt for every Subprogram and Package in a graph-v1 code graph. All context comes from the graph
/// (comments, contracts, callers, callees, state read and written, members) plus the unit's source lines, so a
/// summary can only restate what is there. The input hash covers the system prompt and the user prompt: any change
/// to the code, its neighbours or the prompt makes the cached summary stale.
/// </summary>
public static class SummaryInputs
{
    /// <summary>Longest source excerpt sent for one unit, in lines.</summary>
    public const int MaxSourceLines = 300;

    private const int MaxNames = 15;
    private const int MaxMembers = 60;

    public static IReadOnlyList<SummaryInput> Build(string codeGraphPath, string sourceDir)
    {
        using var graph = JsonDocument.Parse(File.ReadAllBytes(codeGraphPath));
        var nodes = graph.RootElement.GetProperty("nodes").EnumerateArray()
            .Select(n => new Node(n.GetProperty("id").GetString()!, n.GetProperty("label").GetString()!, Props(n.GetProperty("props"))))
            .ToList();
        var byId = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var edges = graph.RootElement.GetProperty("edges").EnumerateArray()
            .Select(e => new Edge(e.GetProperty("type").GetString()!, e.GetProperty("from").GetString()!, e.GetProperty("to").GetString()!))
            .ToList();
        var outgoing = edges.ToLookup(e => (e.Type, e.From));
        var incoming = edges.ToLookup(e => (e.Type, e.To));
        var sources = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string[] Lines(string file)
        {
            if (!sources.TryGetValue(file, out var lines))
                sources[file] = lines = File.ReadAllLines(Path.Combine(sourceDir, file), Encoding.Latin1);
            return lines;
        }

        var context = new Context(byId, outgoing, incoming, Lines);
        return nodes
            .Where(n => n.Label is "Subprogram" or "Package")
            .Select(n => n.Label == "Subprogram" ? SubprogramPrompt(n, context) : PackagePrompt(n, context))
            .Select(p => new SummaryInput(p.Id, p.Prompt, Hash(p.Prompt)))
            .OrderBy(i => i.Id, StringComparer.Ordinal)
            .ToList();
    }

    public static string Hash(string prompt) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(SummaryPrompt.System + "\n\n" + prompt)));

    private static (string Id, string Prompt) SubprogramPrompt(Node unit, Context c)
    {
        var o = new StringBuilder();
        o.Append($"Unit: {unit.Prop("kind")} {unit.Prop("qname")} in {unit.Prop("file")}\n");
        Field(o, "Comment above it", unit.Prop("doc"));
        Field(o, "Global contract", unit.Prop("global"));
        Field(o, "Depends contract", unit.Prop("depends"));
        Field(o, "Refined Global", unit.Prop("refinedGlobal"));
        Field(o, "Refined Depends", unit.Prop("refinedDepends"));
        Field(o, "Pre", unit.Prop("pre"));
        Field(o, "Post", unit.Prop("post"));
        Field(o, "Calls", c.Names("CALLS", unit.Id, outgoing: true));
        Field(o, "Called by", c.Names("CALLS", unit.Id, outgoing: false));
        Field(o, "Reads package state", c.Names("READS", unit.Id, outgoing: true));
        Field(o, "Writes package state", c.Names("WRITES", unit.Id, outgoing: true));
        o.Append("Source:\n").Append(Excerpt(c, unit.Prop("file"), unit.Prop("line"), unit.Prop("endLine")));
        return (unit.Id, o.ToString());
    }

    private static (string Id, string Prompt) PackagePrompt(Node unit, Context c)
    {
        var o = new StringBuilder();
        var body = unit.Prop("bodyFile");
        o.Append($"Unit: package {unit.Prop("qname")} in {unit.Prop("file")}{(body.Length > 0 ? $" (body {body})" : "")}\n");
        Field(o, "Comment above it", unit.Prop("doc"));
        var members = c.Outgoing[("CONTAINS", unit.Id)].Select(e => c.Nodes[e.To]).ToList();
        var subprograms = members.Where(m => m.Label == "Subprogram").Take(MaxMembers)
            .Select(m => $"- {m.Prop("kind")} {m.Prop("name")}{Gist(m)}").ToList();
        var state = members.Where(m => m.Label == "Variable").Take(MaxMembers)
            .Select(m => $"- {m.Prop("kind")} {m.Prop("qname").Split('.')[^1]}{(m.Prop("type").Length > 0 ? $" : {m.Prop("type")}" : "")}").ToList();
        var nested = members.Where(m => m.Label == "Package").Select(m => m.Prop("qname")).ToList();
        if (subprograms.Count > 0) o.Append("Subprograms:\n").Append(string.Join("\n", subprograms)).Append('\n');
        if (state.Count > 0) o.Append("State and constants:\n").Append(string.Join("\n", state)).Append('\n');
        Field(o, "Nested packages", string.Join(", ", nested));
        // The spec from the package's first line on: types-only packages have nothing else to show.
        var specEnd = c.Lines(unit.Prop("file")).Length.ToString(CultureInfo.InvariantCulture);
        o.Append("Spec source:\n").Append(Excerpt(c, unit.Prop("file"), unit.Prop("line"), specEnd));
        return (unit.Id, o.ToString());
    }

    /// <summary>The first sentence or so of a member's "Description:" comment, as Tokeneer writes them.</summary>
    private static string Gist(Node member)
    {
        var doc = member.Prop("doc");
        if (doc.Length == 0) return "";
        var at = doc.IndexOf("Description:", StringComparison.Ordinal);
        var text = at >= 0 ? doc[(at + "Description:".Length)..] : doc;
        var paragraph = text.Split("\n\n", 2, StringSplitOptions.TrimEntries)[0];
        if (at < 0 && paragraph == member.Prop("name")) return "";
        var flat = string.Join(' ', paragraph.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
        if (flat.Length == 0) return "";
        return ": " + (flat.Length > 160 ? flat[..157] + "..." : flat);
    }

    private static string Excerpt(Context c, string file, string line, string endLine)
    {
        var lines = c.Lines(file);
        var start = int.Parse(line) - 1;
        var end = Math.Min(int.Parse(endLine), lines.Length);
        var shown = lines[start..Math.Min(end, start + MaxSourceLines)];
        var text = string.Join("\n", shown);
        return end - start > MaxSourceLines ? text + $"\n(... {end - start - MaxSourceLines} more lines not shown)" : text;
    }

    private static void Field(StringBuilder o, string label, string value)
    {
        if (value.Length > 0) o.Append(label).Append(": ").Append(value).Append('\n');
    }

    private static Dictionary<string, string> Props(JsonElement props) =>
        props.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind switch
        {
            JsonValueKind.String => p.Value.GetString()!,
            JsonValueKind.Array => string.Join(", ", p.Value.EnumerateArray().Select(v => v.ToString())),
            _ => p.Value.ToString(),
        }, StringComparer.Ordinal);

    private sealed record Node(string Id, string Label, Dictionary<string, string> Props)
    {
        public string Prop(string name) => Props.TryGetValue(name, out var v) ? v : "";
    }

    private sealed record Edge(string Type, string From, string To);

    private sealed record Context(
        Dictionary<string, Node> Nodes,
        ILookup<(string, string), Edge> Outgoing,
        ILookup<(string, string), Edge> Incoming,
        Func<string, string[]> Lines)
    {
        /// <summary>Qualified names at the other end of a unit's edges, without overload signatures.</summary>
        public string Names(string type, string id, bool outgoing) => string.Join(", ",
            (outgoing ? Outgoing[(type, id)].Select(e => e.To) : Incoming[(type, id)].Select(e => e.From))
                .Select(other => other.Split(':', 2)[1].Split('(')[0]).Distinct(StringComparer.Ordinal).Take(MaxNames));
    }
}
