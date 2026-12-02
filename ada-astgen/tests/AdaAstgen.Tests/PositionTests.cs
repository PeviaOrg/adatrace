using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AdaAstgen.Tests;

/// <summary>
/// Positions in the JSON AST: line/col (UTF-16) and byte (raw file) must point at the same text, for
/// Unicode identifiers, CRLF line endings, a UTF-8 BOM and Latin-1 input.
/// </summary>
public sealed class PositionTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Theory]
    [InlineData("unicode_identifiers.adb")]
    [InlineData("crlf_line_endings.adb")]
    [InlineData("hello.adb")]
    public void Every_leaf_text_equals_its_slice_by_bytes_and_by_line_and_column(string fixture)
    {
        var source = Path.Combine(RepoPaths.Fixtures, fixture);
        var run = AstgenRun.Execute(source, "-o", _dir.Combine("out"));
        Assert.Equal(0, run.ExitCode);

        AssertPositionsConsistent(File.ReadAllBytes(source), Encoding.UTF8, preambleLength: 0, run.ReadJson(fixture + ".json"));
    }

    [Fact]
    public void Unicode_identifiers_keep_their_text_and_use_utf16_columns()
    {
        var run = AstgenRun.Execute(Path.Combine(RepoPaths.Fixtures, "unicode_identifiers.adb"), "-o", _dir.Combine("out"));
        using var ast = run.ReadJson("unicode_identifiers.adb.json");
        var identifiers = Json.Nodes(ast).Where(n => n.Kind() == "identifier").Select(n => n.Text()).ToHashSet();

        Assert.Contains("Größe", identifiers);
        Assert.Contains("Ωμέγα", identifiers);
        Assert.Contains("Café_Bar", identifiers);

        // "😀 crème brûlée" including its quotes: 17 UTF-16 code units (the emoji is a surrogate pair, 2 units)
        // and 22 UTF-8 bytes (quotes 2, emoji 4, spaces 2, "crème" 6, "brûlée" 8).
        var literal = Json.Nodes(ast).Single(n => n.Kind() == "string_literal" && n.Text()!.Contains("😀"));
        Assert.Equal(literal.Line("start"), literal.Line("end"));
        Assert.Equal(17, literal.Col("end") - literal.Col("start"));
        Assert.Equal(22, literal.Byte("end") - literal.Byte("start"));
        Assert.Equal("utf-8", ast.RootElement.GetProperty("encoding").GetString());
    }

    [Fact]
    public void Crlf_fixture_really_has_crlf_line_endings()
    {
        // If git normalized this file, the CRLF tests would silently test LF. See .gitattributes.
        var bytes = File.ReadAllBytes(Path.Combine(RepoPaths.Fixtures, "crlf_line_endings.adb"));
        var lfCount = bytes.Count(b => b == (byte)'\n');
        var crlfCount = Enumerable.Range(1, bytes.Length - 1).Count(i => bytes[i] == '\n' && bytes[i - 1] == '\r');

        Assert.True(lfCount > 10);
        Assert.Equal(lfCount, crlfCount);
    }

    [Fact]
    public void Crlf_line_endings_give_lf_based_lines_and_exact_byte_offsets()
    {
        var run = AstgenRun.Execute(Path.Combine(RepoPaths.Fixtures, "crlf_line_endings.adb"), "-o", _dir.Combine("out"));
        using var ast = run.ReadJson("crlf_line_endings.adb.json");

        var twice = Json.Nodes(ast).First(n => n.Kind() == "identifier" && n.Text() == "Twice");
        Assert.Equal(5, twice.Line("start"));
        Assert.Equal(13, twice.Col("start"));
        Assert.Equal(15, ast.RootElement.GetProperty("lineCount").GetInt32());
    }

    [Fact]
    public void Utf8_bom_is_reported_and_counted_in_byte_offsets()
    {
        var text = "procedure Größe is\nbegin\n   null;\nend Größe;\n";
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();
        var source = _dir.WriteBytes("in/bom.adb", bytes);

        var run = AstgenRun.Execute(source, "-o", _dir.Combine("out"));
        using var ast = run.ReadJson("bom.adb.json");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("utf-8-bom", ast.RootElement.GetProperty("encoding").GetString());
        Assert.Equal(3, Json.Nodes(ast).First(n => n.Kind() == "procedure").Byte("start"));
        AssertPositionsConsistent(bytes, Encoding.UTF8, preambleLength: 3, ast);
    }

    [Fact]
    public void Invalid_utf8_is_read_as_latin1_with_one_byte_per_character()
    {
        var latin1 = Encoding.Latin1.GetBytes("--  café in ISO-8859-1\nprocedure Café is\nbegin\n   null;\nend Café;\n");
        var source = _dir.WriteBytes("in/latin1.adb", latin1);

        var run = AstgenRun.Execute(source, "-o", _dir.Combine("out"));
        using var ast = run.ReadJson("latin1.adb.json");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal("latin-1", ast.RootElement.GetProperty("encoding").GetString());
        Assert.Contains(Json.Nodes(ast), n => n.Kind() == "identifier" && n.Text() == "Café");
        AssertPositionsConsistent(latin1, Encoding.Latin1, preambleLength: 0, ast);
    }

    [Fact]
    public void Sha256_is_of_the_raw_file_bytes()
    {
        var source = Path.Combine(RepoPaths.Fixtures, "crlf_line_endings.adb");
        var run = AstgenRun.Execute(source, "-o", _dir.Combine("out"));
        using var ast = run.ReadJson("crlf_line_endings.adb.json");

        var expected = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(source)));
        Assert.Equal(expected, ast.RootElement.GetProperty("sha256").GetString());
    }

    /// <summary>
    /// For every node: its byte range, decoded, equals its line/col range in the decoded text; for leaves both
    /// equal "text". Positions are monotonic (start &lt;= end) and children lie inside their parent.
    /// </summary>
    private static void AssertPositionsConsistent(byte[] raw, Encoding encoding, int preambleLength, JsonDocument ast)
    {
        var text = encoding.GetString(raw, preambleLength, raw.Length - preambleLength);
        var lineStarts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++) if (text[i] == '\n') lineStarts.Add(i + 1);

        int CharIndex(JsonElement node, string position) => lineStarts[node.Line(position) - 1] + node.Col(position) - 1;

        var checkedLeaves = 0;
        foreach (var node in Json.Nodes(ast))
        {
            var (startByte, endByte) = (node.Byte("start"), node.Byte("end"));
            Assert.InRange(startByte, preambleLength, endByte);
            var byBytes = encoding.GetString(raw, startByte, endByte - startByte);
            var byColumns = text[CharIndex(node, "start")..CharIndex(node, "end")];
            Assert.Equal(byColumns, byBytes);

            foreach (var child in node.GetProperty("children").EnumerateArray())
            {
                Assert.InRange(child.Byte("start"), startByte, endByte);
                Assert.InRange(child.Byte("end"), startByte, endByte);
            }

            if (node.IsLeaf())
            {
                Assert.Equal(byBytes, node.Text());
                checkedLeaves++;
            }
            else
            {
                Assert.Null(node.Text());
            }
        }
        Assert.True(checkedLeaves > 5);
    }
}
