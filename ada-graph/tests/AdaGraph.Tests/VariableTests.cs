using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>Package-level state (RM 3.3.1, 3.3.2; SPARK Abstract_State): the data READS, WRITES and FLOWS_TO will point at.</summary>
public sealed class VariableTests
{
    [Fact]
    public void Objects_constants_and_named_numbers_of_spec_and_body_are_variables()
    {
        var g = GraphRun.Of(
            ("p.ads", "package P is\n   A, B : Integer;\n   Limit : constant Natural := 10;\n   Max : constant := 99;\nprivate\n   Hidden : Boolean;\nend P;\n"),
            ("p.adb", "package body P is\n   Count : Natural := 0;\nend P;\n"));

        Assert.Equal(["var:P.A", "var:P.B", "var:P.Count", "var:P.Hidden", "var:P.Limit", "var:P.Max"], g.Ids(GraphLabels.Variable));
        var a = g.Node("var:P.A");
        Assert.Equal("object", a.Str(GraphProps.Kind));
        Assert.Equal("Integer", a.Str(GraphProps.Type));
        Assert.Equal("p.ads", a.Str(GraphProps.File));
        Assert.Equal(2, a.Int(GraphProps.Line));
        Assert.Equal("constant", g.Node("var:P.Limit").Str(GraphProps.Kind));
        Assert.Equal("constant", g.Node("var:P.Max").Str(GraphProps.Kind));
        Assert.False(g.Node("var:P.Max").Has(GraphProps.Type));
        Assert.Equal("p.adb", g.Node("var:P.Count").Str(GraphProps.File));
        Assert.All(g.Ids(GraphLabels.Variable), id => Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:P", id)));
    }

    [Fact]
    public void Abstract_states_are_variables_including_those_with_options()
    {
        var g = GraphRun.Of(("door.ads", """
            package Door
              with Abstract_State => (State,
                                      (Input with External => Async_Writers))
            is
               procedure Poll;
            end Door;
            """));

        Assert.Equal(["var:Door.Input", "var:Door.State"], g.Ids(GraphLabels.Variable));
        Assert.Equal("abstract_state", g.Node("var:Door.State").Str(GraphProps.Kind));
        Assert.Equal(2, g.Node("var:Door.State").Int(GraphProps.Line));
        Assert.Equal(3, g.Node("var:Door.Input").Int(GraphProps.Line));
    }

    [Fact]
    public void Single_abstract_state_without_parentheses()
    {
        var g = GraphRun.Of(("door.ads", "package Door with Abstract_State => State is\nend Door;\n"));

        Assert.Equal(["var:Door.State"], g.Ids(GraphLabels.Variable));
    }

    [Fact]
    public void Deferred_constant_and_its_completion_are_one_variable_without_warning()
    {
        // RM 7.4: the full declaration in the private part completes the visible one.
        var g = GraphRun.Of(("p.ads", "package P is\n   type T is private;\n   Null_T : constant T;\nprivate\n   type T is new Integer;\n   Null_T : constant T := 0;\nend P;\n"));

        Assert.Equal(3, g.Node("var:P.Null_T").Int(GraphProps.Line));
        Assert.Empty(g.Graph.Warnings);
    }

    [Fact]
    public void A_real_duplicate_is_kept_once_with_a_warning()
    {
        var g = GraphRun.Of(("p.ads", "package P is\n   X : Integer;\nend P;\n"), ("p.adb", "package body P is\n   X : Integer;\nend P;\n"));

        Assert.Equal(2, g.Node("var:P.X").Int(GraphProps.Line));
        Assert.Contains(g.Graph.Warnings, w => w.Contains("P.X declared 2 times"));
    }

    [Fact]
    public void Locals_of_subprograms_are_not_variables()
    {
        var g = GraphRun.Of(("p.adb", "package body P is\n   procedure Q is\n      Local : Integer := 0;\n   begin\n      null;\n   end Q;\nend P;\n"));

        Assert.Empty(g.Nodes(GraphLabels.Variable));
    }
}
