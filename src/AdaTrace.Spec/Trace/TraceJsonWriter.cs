using System.Text;
using AdaGraph.Output;

namespace AdaTrace.Spec.Trace;

/// <summary>
/// Writes trace-v1 JSON in graph-v1's layout: header fields one per line, then one node, edge or diagnostic per line,
/// property keys sorted, UTF-8 without BOM, LF. Values are encoded by ada-graph's writer, so both files escape alike.
/// </summary>
public static class TraceJsonWriter
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static byte[] Write(TraceDocument trace)
    {
        var o = new StringBuilder();
        o.Append("{\n  \"schemaVersion\": 1,\n");
        o.Append("  \"tool\": { \"name\": \"adatrace-spec\", \"version\": ").Append(GraphJsonWriter.Json(trace.ToolVersion)).Append(" },\n");
        o.Append("  \"input\": {\n    \"codeGraph\": ").Append(GraphJsonWriter.Json(trace.CodeGraphSha256)).Append(",\n");
        Array(o, "    ", "documents", trace.Documents, d => $"{{ \"path\": {GraphJsonWriter.Json(d.Path)}, \"sha256\": {GraphJsonWriter.Json(d.Sha256)} }}");
        o.Append("\n  },\n");
        Array(o, "  ", "nodes", trace.Nodes, n =>
            $"{{ \"id\": {GraphJsonWriter.Json(n.Id)}, \"label\": {GraphJsonWriter.Json(n.Label)}, \"props\": {GraphJsonWriter.Json(n.Props)} }}");
        o.Append(",\n");
        Array(o, "  ", "edges", trace.Edges, e =>
            $"{{ \"type\": {GraphJsonWriter.Json(e.Type)}, \"from\": {GraphJsonWriter.Json(e.From)}, \"to\": {GraphJsonWriter.Json(e.To)}, \"props\": {GraphJsonWriter.Json(e.Props)} }}");
        o.Append(",\n  \"diagnostics\": {\n");
        Array(o, "    ", "brokenTraces", trace.BrokenTraces, b =>
            $"{{ \"from\": {GraphJsonWriter.Json(b.From)}, \"target\": {GraphJsonWriter.Json(b.Target)}, \"site\": {GraphJsonWriter.Json(b.Site)}, \"reason\": {GraphJsonWriter.Json(b.Reason)} }}");
        o.Append(",\n");
        Array(o, "    ", "unparsed", trace.Unparsed, u =>
            $"{{ \"document\": {GraphJsonWriter.Json(u.Document)}, \"text\": {GraphJsonWriter.Json(u.Text)}, \"reason\": {GraphJsonWriter.Json(u.Reason)} }}");
        o.Append("\n  }\n}\n");
        return Utf8.GetBytes(o.ToString());
    }

    private static void Array<T>(StringBuilder o, string indent, string name, IReadOnlyList<T> items, Func<T, string> item)
    {
        o.Append(indent).Append('"').Append(name).Append("\": [");
        if (items.Count == 0)
        {
            o.Append(']');
            return;
        }
        o.Append('\n');
        for (var i = 0; i < items.Count; i++) o.Append(indent).Append("  ").Append(item(items[i])).Append(i < items.Count - 1 ? ",\n" : "\n");
        o.Append(indent).Append(']');
    }
}
