using System.Text;
using AdaAstgen.Tests;
using AdaGraph.Model;
using AdaGraph.Output;

namespace AdaGraph.Tests;

/// <summary>Cypher output: parameterized batches for loaders, and a literal script for the relate CLI or cypher-shell.</summary>
public sealed class CypherWriterTests(FixtureGraph fixtures) : IClassFixture<FixtureGraph>
{
    [Fact]
    public void Fixtures_script_matches_golden()
    {
        GraphGolden.Check("fixtures.graph.cypher", GraphCypherWriter.WriteScript(fixtures.Run.Graph));
    }

    [Fact]
    public void Script_is_deterministic_utf8_with_lf()
    {
        var script = GraphCypherWriter.WriteScript(fixtures.Run.Graph);

        Assert.Equal(script, GraphCypherWriter.WriteScript(GraphRun.OfDirectory(RepoPaths.Fixtures).Graph));
        Assert.False(script.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.DoesNotContain((byte)'\r', script);
    }

    [Fact]
    public void Statements_create_an_index_then_nodes_by_label_then_edges_by_type()
    {
        var statements = GraphCypherWriter.Statements(fixtures.Run.Graph).ToList();

        Assert.StartsWith("CREATE INDEX", statements[0].Text);
        var nodeStatements = statements.Where(s => s.Text.Contains(" CREATE (n:")).ToList();
        var edgeStatements = statements.Where(s => s.Text.Contains(" MATCH (a:")).ToList();
        Assert.True(statements.IndexOf(nodeStatements[^1]) < statements.IndexOf(edgeStatements[0]), "nodes before edges");
        Assert.All(nodeStatements, s => Assert.Contains($"(n:{GraphLabels.LoadLabel}:", s.Text));
        Assert.Equal(fixtures.Run.Graph.Nodes.Count, nodeStatements.Sum(s => Rows(s).Count));
        Assert.Equal(fixtures.Run.Graph.Edges.Count, edgeStatements.Sum(s => Rows(s).Count));
    }

    [Fact]
    public void Batches_hold_at_most_the_batch_size()
    {
        var statements = GraphCypherWriter.Statements(fixtures.Run.Graph, batchSize: 7);

        Assert.All(statements.Skip(1), s => Assert.InRange(Rows(s).Count, 1, 7));
        Assert.Equal(fixtures.Run.Graph.Nodes.Count + fixtures.Run.Graph.Edges.Count, statements.Skip(1).Sum(s => Rows(s).Count));
    }

    [Theory]
    [InlineData("plain", "'plain'")]
    [InlineData("it's", @"'it\'s'")]
    [InlineData("a\\b", @"'a\\b'")]
    [InlineData("say \"hi\"", @"'say \""hi\""'")]
    [InlineData("line1\nline2", @"'line1\nline2'")]
    [InlineData("crlf\r\n", @"'crlf\u000d\n'")]
    [InlineData("tab\t", @"'tab\t'")]
    [InlineData("bell\u0007", @"'bell\u0007'")]
    [InlineData("café 😀", "'café 😀'")]
    public void String_literals_use_only_escapes_Relate_accepts(string value, string literal)
    {
        // Relate's lexer (checked against relate 1.0.1): \\ \' \" \n \t \uXXXX work; '' is a syntax error and \r is kept
        // as two characters, so a carriage return must be \u000d.
        Assert.Equal(literal, GraphCypherWriter.Literal(value));
    }

    [Fact]
    public void Property_values_become_cypher_literals()
    {
        Assert.Equal("42", GraphCypherWriter.Literal(42));
        Assert.Equal("true", GraphCypherWriter.Literal(true));
        Assert.Equal("['a', 'b']", GraphCypherWriter.Literal(new List<string> { "a", "b" }));
        Assert.Equal("[1, 2]", GraphCypherWriter.Literal(new List<int> { 1, 2 }));
        Assert.Equal("{line: 3, qname: 'P.Q'}", GraphCypherWriter.Literal(new Dictionary<string, object> { ["qname"] = "P.Q", ["line"] = 3 }));
    }

    private static IReadOnlyList<object> Rows(CypherStatement statement) => (IReadOnlyList<object>)statement.Parameters["rows"]!;
}
