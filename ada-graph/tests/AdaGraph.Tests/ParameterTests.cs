using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>Parameters (RM 6.1): one node per name, in order, with mode and subtype as ada2cpg records them.</summary>
public sealed class ParameterTests
{
    private static GraphRun Run(string spec) => GraphRun.Of(("p.ads", $"package P is\n   {spec}\nend P;\n"));

    [Fact]
    public void Each_name_is_a_parameter_in_declaration_order()
    {
        var g = Run("procedure Q (A, B : Integer; C : Boolean);");

        const string q = "sub:P.Q(Integer;Integer;Boolean)";
        Assert.Equal(
            [GraphIds.Parameter("P.Q(Integer;Integer;Boolean)", "A"), GraphIds.Parameter("P.Q(Integer;Integer;Boolean)", "B"),
             GraphIds.Parameter("P.Q(Integer;Integer;Boolean)", "C")],
            g.Targets(GraphEdgeTypes.Contains, q));
        Assert.Equal([1, 2, 3], g.Targets(GraphEdgeTypes.Contains, q).Select(id => g.Node(id).Int(GraphProps.Index)));
    }

    [Fact]
    public void Modes_are_explicit_with_in_as_the_default()
    {
        var g = Run("procedure Q (A : Integer; B : in Integer; C : out Integer; D : in out Integer; E : access Integer);");

        string Mode(string name) => g.Node(GraphIds.Parameter("P.Q(Integer;Integer;Integer;Integer;access Integer)", name)).Str(GraphProps.Mode);
        Assert.Equal(["in", "in", "out", "in out", "in"], new[] { "A", "B", "C", "D", "E" }.Select(Mode));
    }

    [Fact]
    public void Subtype_is_written_text_with_whitespace_collapsed()
    {
        var g = Run("procedure Q (X : not null\n      access   Ada . Text_IO.File_Type; Y : Integer := 3);");

        const string fullName = "P.Q(not null access Ada . Text_IO.File_Type;Integer)";
        Assert.True(g.HasNode(GraphIds.Subprogram(fullName)));
        Assert.Equal("not null access Ada . Text_IO.File_Type", g.Node(GraphIds.Parameter(fullName, "X")).Str(GraphProps.Type));
        Assert.Equal("Integer", g.Node(GraphIds.Parameter(fullName, "Y")).Str(GraphProps.Type));
    }

    [Fact]
    public void Merged_subprogram_has_one_set_of_parameters()
    {
        var g = GraphRun.Of(
            ("p.ads", "package P is\n   procedure Q (X : Integer);\nend P;\n"),
            ("p.adb", "package body P is\n   procedure Q (X : Integer) is\n   begin\n      null;\n   end Q;\nend P;\n"));

        Assert.Single(g.Nodes(GraphLabels.Parameter));
    }
}
