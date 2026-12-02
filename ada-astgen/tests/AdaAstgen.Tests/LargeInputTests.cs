using System.Text;

namespace AdaAstgen.Tests;

/// <summary>Large and deep inputs: generated at test time, so no 10k-line file is committed.</summary>
public sealed class LargeInputTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void A_ten_thousand_line_file_converts_with_correct_final_positions()
    {
        var source = TenThousandLinePackageBody(out var lineCount);
        var path = _dir.Write("in/big_package.adb", source);

        var run = AstgenRun.Execute(path, "-o", _dir.Combine("out"));
        using var ast = run.ReadJson("big_package.adb.json");

        Assert.Equal(0, run.ExitCode);
        Assert.True(lineCount >= 10_000);
        Assert.Equal(lineCount, ast.RootElement.GetProperty("lineCount").GetInt32());
        Assert.Equal(0, ast.RootElement.GetProperty("errorCount").GetInt32());

        var nodes = Json.Nodes(ast).ToList();
        Assert.Equal(nodes.Count, ast.RootElement.GetProperty("nodeCount").GetInt32());
        Assert.Equal(2_000, nodes.Count(n => n.Kind() == "subprogram_body"));
        var lastIdentifier = nodes.Last(n => n.Kind() == "identifier");
        Assert.Equal("Big_Package", lastIdentifier.Text());
        Assert.Equal(lineCount, lastIdentifier.Line("start"));
        Assert.Equal(Encoding.UTF8.GetByteCount(source) - "Big_Package;\n".Length, lastIdentifier.Byte("start"));
    }

    [Fact]
    public void A_very_long_flat_expression_converts()
    {
        // tree-sitter-ada parses "a & b & c ..." as one flat list, so this is wide rather than deep.
        var expression = string.Join(" & ", Enumerable.Repeat("\"x\"", 20_000));
        var path = _dir.Write("in/wide.ads", $"package Wide is\n   S : constant String := {expression};\nend Wide;\n");

        var run = AstgenRun.Execute(path, "-o", _dir.Combine("out"));
        using var ast = run.ReadJson("wide.ads.json");

        Assert.Equal(0, run.ExitCode);
        Assert.True(ast.RootElement.GetProperty("nodeCount").GetInt32() > 20_000);
    }

    [Fact]
    public void A_deeply_nested_expression_is_written_without_stack_overflow()
    {
        const int depth = 5_000;
        var expression = new string('(', depth) + "1" + new string(')', depth);
        var path = _dir.Write("in/deep.ads", $"package Deep is\n   N : constant Integer := {expression};\nend Deep;\n");

        var run = AstgenRun.Execute(path, "-o", _dir.Combine("out"));
        using var ast = run.ReadJson("deep.ads.json");

        Assert.Equal(0, run.ExitCode);
        var literal = Json.Nodes(ast).Single(n => n.Kind() == "numeric_literal");
        Assert.Equal(depth, literal.Byte("start") - Json.Nodes(ast).First(n => n.Text() == "(").Byte("start"));
        Assert.True(TreeDepth(ast) > depth, "the JSON should nest at least once per parenthesis");
    }

    private static int TreeDepth(System.Text.Json.JsonDocument ast)
    {
        var max = 0;
        var pending = new Stack<(System.Text.Json.JsonElement Node, int Depth)>();
        pending.Push((ast.RootElement.GetProperty("root"), 1));
        while (pending.Count > 0)
        {
            var (node, depth) = pending.Pop();
            max = Math.Max(max, depth);
            foreach (var child in node.GetProperty("children").EnumerateArray()) pending.Push((child, depth + 1));
        }
        return max;
    }

    /// <summary>A package body of 2,000 five-line procedures plus its frame, 10,003 lines in all.</summary>
    private static string TenThousandLinePackageBody(out int lineCount)
    {
        var text = new StringBuilder("package body Big_Package is\n");
        for (var i = 0; i < 2_000; i++)
        {
            text.Append($"   procedure P{i} (X : in out Integer) is\n")
                .Append("   begin\n")
                .Append($"      X := X + {i};\n")
                .Append($"   end P{i};\n")
                .Append('\n');
        }
        text.Append("end Big_Package;\n");
        var result = text.ToString();
        lineCount = result.Count(c => c == '\n');
        return result;
    }
}
