using System.Globalization;
using System.Text;
using AdaGraph.Model;

namespace AdaGraph.Output;

/// <summary>A Cypher statement and its parameters (<c>$rows</c>), ready for a driver such as Relate.Net.</summary>
public sealed record CypherStatement(string Text, IReadOnlyDictionary<string, object?> Parameters);

/// <summary>
/// graph-v1 as Cypher, for Relate or Neo4j, into an empty database:
/// <list type="number">
/// <item>an index on <c>id</c> for the shared <see cref="GraphLabels.LoadLabel"/>;</item>
/// <item>nodes, one statement per label and batch: <c>UNWIND $rows AS row CREATE (n:AdaNode:Label) SET n = row.props, n.id = row.id</c>;</item>
/// <item>edges, one statement per type and batch, matching their ends by id.</item>
/// </list>
/// <see cref="Statements"/> gives parameterized statements for a driver; <see cref="WriteScript"/> inlines the rows as
/// literals for a CLI. Literals use only the escapes Relate's lexer accepts (checked against relate 1.0.1).
/// Diagnostics stay in the JSON; they are not graph data.
/// </summary>
public static class GraphCypherWriter
{
    public const int DefaultBatchSize = 500;
    private const string RowsParameter = "rows";
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static IReadOnlyList<CypherStatement> Statements(GraphDocument graph, int batchSize = DefaultBatchSize)
    {
        var statements = new List<CypherStatement>
        {
            new($"CREATE INDEX ada_node_id FOR (n:{GraphLabels.LoadLabel}) ON (n.id)", new Dictionary<string, object?>()),
        };

        foreach (var label in GraphLabels.All)
        {
            var rows = graph.Nodes.Where(n => n.Label == label)
                .Select(n => (object)new Dictionary<string, object> { ["id"] = n.Id, ["props"] = n.Props });
            statements.AddRange(Batches(rows, batchSize,
                $"UNWIND ${RowsParameter} AS row CREATE (n:{GraphLabels.LoadLabel}:{label}) SET n = row.props, n.id = row.id"));
        }

        foreach (var type in GraphEdgeTypes.All)
        {
            var rows = graph.Edges.Where(e => e.Type == type)
                .Select(e => (object)new Dictionary<string, object> { ["from"] = e.From, ["to"] = e.To, ["props"] = e.Props });
            statements.AddRange(Batches(rows, batchSize,
                $"UNWIND ${RowsParameter} AS row MATCH (a:{GraphLabels.LoadLabel} {{id: row.from}}), (b:{GraphLabels.LoadLabel} {{id: row.to}}) " +
                $"CREATE (a)-[r:{type}]->(b) SET r = row.props"));
        }
        return statements;
    }

    /// <summary>The statements with their rows inlined, one row per line, each statement ending in <c>;</c>.</summary>
    public static byte[] WriteScript(GraphDocument graph)
    {
        var o = new StringBuilder();
        foreach (var statement in Statements(graph))
        {
            if (!statement.Parameters.TryGetValue(RowsParameter, out var rows))
            {
                o.Append(statement.Text).Append(";\n");
                continue;
            }
            var list = (IReadOnlyList<object>)rows!;
            var inlined = "[\n" + string.Join(",\n", list.Select(r => "  " + Literal(r))) + "\n]";
            o.Append(statement.Text.Replace("$" + RowsParameter, inlined, StringComparison.Ordinal)).Append(";\n");
        }
        return Utf8.GetBytes(o.ToString());
    }

    /// <summary>A Cypher literal for a graph-v1 value, a row, or a list of them. Map keys are written sorted.</summary>
    public static string Literal(object value) => value switch
    {
        string s => StringLiteral(s),
        int i => i.ToString(CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        IReadOnlyDictionary<string, object> map => MapLiteral(map),
        IEnumerable<string> strings => "[" + string.Join(", ", strings.Select(StringLiteral)) + "]",
        IEnumerable<int> ints => "[" + string.Join(", ", ints.Select(i => i.ToString(CultureInfo.InvariantCulture))) + "]",
        _ => throw new InvalidOperationException($"ada-graph bug: no Cypher literal for {value.GetType()}"),
    };

    private static string MapLiteral(IReadOnlyDictionary<string, object> map) =>
        "{" + string.Join(", ", map.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}: {Literal(kv.Value)}")) + "}";

    private static string StringLiteral(string value)
    {
        var o = new StringBuilder(value.Length + 2).Append('\'');
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            switch (c)
            {
                case '\\': o.Append("\\\\"); break;
                case '\'': o.Append("\\'"); break;
                case '"': o.Append("\\\""); break;
                case '\n': o.Append("\\n"); break;
                case '\t': o.Append("\\t"); break;
                case < ' ': Unicode(o, c); break; // includes CR: Relate keeps "\r" as two characters
                case var high when char.IsHighSurrogate(high) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]):
                    o.Append(high).Append(value[++i]);
                    break;
                case var lone when char.IsSurrogate(lone): Unicode(o, lone); break;
                default: o.Append(c); break;
            }
        }
        return o.Append('\'').ToString();
    }

    private static void Unicode(StringBuilder o, char c) => o.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));

    private static IEnumerable<CypherStatement> Batches(IEnumerable<object> rows, int batchSize, string text) =>
        rows.Chunk(batchSize).Select(batch => new CypherStatement(text, new Dictionary<string, object?> { [RowsParameter] = batch.ToList() }));
}
