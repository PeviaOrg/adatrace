using System.Globalization;
using System.Text;
using AdaGraph.Model;

namespace AdaGraph.Output;

/// <summary>
/// Writes graph-v1 JSON (docs/schema/graph-v1.md). The bytes are fully determined by the graph: header fields one
/// per line, then one node, edge or diagnostic per line so golden-file diffs stay reviewable; property keys sorted
/// ordinally; UTF-8 without BOM, LF. Like ada-astgen's writer, only '"', '\', control characters and lone surrogates
/// are escaped, so the output doesn't depend on the .NET version's encoder.
/// </summary>
public static class GraphJsonWriter
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static byte[] Write(GraphDocument graph)
    {
        var o = new StringBuilder();
        o.Append("{\n  \"schemaVersion\": 1,\n");
        o.Append("  \"tool\": { \"name\": \"ada-graph\", \"version\": ").Append(Str(graph.ToolVersion)).Append(" },\n");
        o.Append("  \"input\": { \"astgenVersion\": ").Append(Str(graph.Input.AstgenVersion))
            .Append(", \"grammarCommit\": ").Append(Str(graph.Input.GrammarCommit))
            .Append(", \"files\": ").Append(Num(graph.Input.Files)).Append(" },\n");

        Array(o, "  ", "nodes", graph.Nodes, n =>
            $"{{ \"id\": {Str(n.Id)}, \"label\": {Str(n.Label)}, \"props\": {Props(n.Props)} }}");
        o.Append(",\n");
        Array(o, "  ", "edges", graph.Edges, e =>
            $"{{ \"type\": {Str(e.Type)}, \"from\": {Str(e.From)}, \"to\": {Str(e.To)}, \"props\": {Props(e.Props)} }}");
        o.Append(",\n");

        var d = graph.Diagnostics;
        o.Append("  \"diagnostics\": {\n");
        Array(o, "    ", "unresolvedCalls", d.UnresolvedCalls, UnresolvedJson);
        o.Append(",\n");
        Array(o, "    ", "ambiguousCalls", d.AmbiguousCalls, a =>
            $"{{ \"site\": {Str(a.Site)}, \"name\": {Str(a.Name)}, \"candidates\": {Value(a.Candidates)} }}");
        o.Append(",\n");
        Array(o, "    ", "unresolvedNames", d.UnresolvedNames, UnresolvedJson);
        o.Append(",\n");
        Array(o, "    ", "parseErrors", d.ParseErrors, p => $"{{ \"site\": {Str(p.Site)}, \"kind\": {Str(p.Kind)} }}");
        o.Append("\n  }\n}\n");
        return Utf8.GetBytes(o.ToString());
    }

    /// <summary>A string as a JSON string literal, escaped as graph-v1 writes it (for other writers of the same layout).</summary>
    public static string Json(string value) => Str(value);

    /// <summary>A property map as a JSON object, keys sorted, values as graph-v1 writes them.</summary>
    public static string Json(IReadOnlyDictionary<string, object> props) => Props(props);

    private static string UnresolvedJson(Unresolved u) =>
        $"{{ \"site\": {Str(u.Site)}, \"name\": {Str(u.Name)}, \"reason\": {Str(u.Reason)} }}";

    private static void Array<T>(StringBuilder o, string indent, string name, IReadOnlyList<T> items, Func<T, string> item)
    {
        o.Append(indent).Append(Str(name)).Append(": [");
        if (items.Count == 0)
        {
            o.Append(']');
            return;
        }
        o.Append('\n');
        for (var i = 0; i < items.Count; i++)
        {
            o.Append(indent).Append("  ").Append(item(items[i]));
            o.Append(i < items.Count - 1 ? ",\n" : "\n");
        }
        o.Append(indent).Append(']');
    }

    private static string Props(IReadOnlyDictionary<string, object> props)
    {
        if (props.Count == 0) return "{}";
        var entries = props.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{Str(p.Key)}: {Value(p.Value)}");
        return "{ " + string.Join(", ", entries) + " }";
    }

    private static string Value(object value) => value switch
    {
        string s => Str(s),
        int i => Num(i),
        bool b => b ? "true" : "false",
        IEnumerable<string> strings => "[" + string.Join(", ", strings.Select(Str)) + "]",
        IEnumerable<int> ints => "[" + string.Join(", ", ints.Select(Num)) + "]",
        _ => throw new InvalidOperationException($"ada-graph bug: property value of type {value.GetType()} is not Cypher-storable"),
    };

    private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Str(string value)
    {
        var o = new StringBuilder(value.Length + 2).Append('"');
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            switch (c)
            {
                case '"': o.Append("\\\""); break;
                case '\\': o.Append("\\\\"); break;
                case '\n': o.Append("\\n"); break;
                case '\r': o.Append("\\r"); break;
                case '\t': o.Append("\\t"); break;
                case '\b': o.Append("\\b"); break;
                case '\f': o.Append("\\f"); break;
                case < ' ': o.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); break;
                case var high when char.IsHighSurrogate(high) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]):
                    o.Append(high).Append(value[++i]);
                    break;
                case var lone when char.IsSurrogate(lone):
                    o.Append("\\u").Append(((int)lone).ToString("x4", CultureInfo.InvariantCulture));
                    break;
                default: o.Append(c); break;
            }
        }
        return o.Append('"').ToString();
    }
}
