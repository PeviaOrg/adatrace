using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>SPARK aspects (RM 13.1.1) and the comment blocks that document a subprogram, including Tokeneer's trace tags.</summary>
public sealed class AspectAndDocTests
{
    private const string Spec = """
        package Door
          with Abstract_State => State
        is
           X : Integer;   -- trailing comment, not documentation

           ------------------------------------------------------------------
           -- Poll
           --
           -- Description:
           --    Polls the door.
           --
           -- Traceunit : C.Door.Poll
           -- Traceto   : FD.Door.Poll
           -- traceto   : FD.Interfac.TISPoll
           ------------------------------------------------------------------
           procedure Poll (N : Natural)
             with Global  => (In_Out => State),
                  Depends => (State =>+ N),
                  Pre     => N >
                               0,
                  Post'Class => True;
        end Door;
        """;

    private const string Body = """
        package body Door
          with Refined_State => (State => Current)
        is
           Current : Natural := 0;

           ------------------------------------------------------------------
           -- Poll
           --
           -- Implementation Notes:
           --    None.
           --
           -- Traceto : FD.Door.Poll
           -- Traceto : FD.Latch.Update
           ------------------------------------------------------------------
           procedure Poll (N : Natural)
             with Refined_Global  => (In_Out => Current),
                  Refined_Depends => (Current =>+ N)
           is
           begin
              Current := N;
           end Poll;
        end Door;
        """;

    private static GraphNode Poll() =>
        GraphRun.Of(("door.ads", Spec), ("door.adb", Body)).Node("sub:Door.Poll(Natural)");

    [Fact]
    public void Contract_aspects_of_spec_and_body_are_combined_as_written_text()
    {
        var poll = Poll();

        Assert.Equal("(In_Out => State)", poll.Str(GraphProps.Global));
        Assert.Equal("(State =>+ N)", poll.Str(GraphProps.Depends));
        Assert.Equal("N > 0", poll.Str(GraphProps.Pre));
        Assert.Equal("(In_Out => Current)", poll.Str(GraphProps.RefinedGlobal));
        Assert.Equal("(Current =>+ N)", poll.Str(GraphProps.RefinedDepends));
        Assert.False(poll.Has(GraphProps.Post), "Post'Class is not Post");
    }

    [Fact]
    public void Doc_is_the_comment_block_above_the_spec_without_separator_lines()
    {
        Assert.Equal(
            "Poll\n\nDescription:\n   Polls the door.\n\nTraceunit : C.Door.Poll\nTraceto   : FD.Door.Poll\ntraceto   : FD.Interfac.TISPoll",
            Poll().Str(GraphProps.Doc));
    }

    [Fact]
    public void Trace_tags_from_spec_and_body_are_combined_without_duplicates()
    {
        var poll = Poll();

        Assert.Equal("C.Door.Poll", poll.Str(GraphProps.TraceUnit));
        Assert.Equal(["FD.Door.Poll", "FD.Interfac.TISPoll", "FD.Latch.Update"], poll.Strings(GraphProps.TraceTo));
    }

    [Fact]
    public void Body_doc_is_used_when_the_spec_has_none()
    {
        var g = GraphRun.Of(("q.adb", "package body Q is\n   -- Does nothing.\n   procedure R is\n   begin\n      null;\n   end R;\nend Q;\n"));

        Assert.Equal("Does nothing.", g.Node("sub:Q.R()").Str(GraphProps.Doc));
    }

    [Fact]
    public void Doc_loses_the_blocks_common_indentation_only()
    {
        var g = GraphRun.Of(("q.ads", "package Q is\n   --  Resets the counter.\n   --    Indented detail.\n   procedure R;\nend Q;\n"));

        Assert.Equal("Resets the counter.\n  Indented detail.", g.Node("sub:Q.R()").Str(GraphProps.Doc));
    }

    [Fact]
    public void A_blank_line_ends_the_doc_block_and_trailing_comments_are_not_doc()
    {
        var g = GraphRun.Of(("q.ads", "package Q is\n   -- unrelated\n\n   X : Integer; -- about X\n   procedure R;\nend Q;\n"));

        Assert.False(g.Node("sub:Q.R()").Has(GraphProps.Doc));
    }

    [Fact]
    public void Subprogram_spark_mode_is_recorded()
    {
        var g = GraphRun.Of(("q.ads", "package Q is\n   procedure R with SPARK_Mode => Off;\n   procedure S with SPARK_Mode;\nend Q;\n"));

        Assert.Equal("Off", g.Node("sub:Q.R()").Str(GraphProps.SparkMode));
        Assert.Equal("On", g.Node("sub:Q.S()").Str(GraphProps.SparkMode));
    }
}
