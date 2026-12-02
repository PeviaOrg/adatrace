using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>
/// READS, WRITES, FLOWS_TO and CONSTITUENT_OF: package state and data flow from SPARK contracts (Global, Depends,
/// Refined_State; SPARK RM 6.1.4, 6.1.5, 7.2.2), and from bodies for subprograms without a Global contract.
/// </summary>
public sealed class DataFlowTests
{
    private static IReadOnlyList<string> Via(GraphRun g, string from, string to) =>
        (IReadOnlyList<string>)g.Graph.Edges.Single(e => e.Type == GraphEdgeTypes.FlowsTo && e.From == from && e.To == to).Props[GraphProps.Via];

    private static string Source(GraphRun g, string type, string from, string to) =>
        (string)g.Graph.Edges.Single(e => e.Type == type && e.From == from && e.To == to).Props[GraphProps.Source];

    private const string StatePackage = """
        package S is
           A, B, C, D : Integer;
           procedure In_Only with Global => A;
           procedure In_List with Global => (A, B);
           procedure Modes with Global => (Input => A, Output => (B, C), In_Out => D, Proof_In => B);
           procedure Nothing with Global => null;
        end S;
        """;

    [Fact]
    public void Global_modes_become_reads_and_writes()
    {
        var g = GraphRun.Of(("s.ads", StatePackage));

        Assert.Equal(["var:S.A"], g.Targets(GraphEdgeTypes.Reads, "sub:S.In_Only()"));
        Assert.Equal(["var:S.A", "var:S.B"], g.Targets(GraphEdgeTypes.Reads, "sub:S.In_List()"));
        Assert.Equal(["var:S.A", "var:S.D"], g.Targets(GraphEdgeTypes.Reads, "sub:S.Modes()"));
        Assert.Equal(["var:S.B", "var:S.C", "var:S.D"], g.Targets(GraphEdgeTypes.Writes, "sub:S.Modes()"));
        Assert.Empty(g.Targets(GraphEdgeTypes.Reads, "sub:S.Nothing()"));
        Assert.Empty(g.Targets(GraphEdgeTypes.Writes, "sub:S.Nothing()"));
        Assert.Equal("global", Source(g, GraphEdgeTypes.Reads, "sub:S.Modes()", "var:S.A"));
    }

    [Fact]
    public void Global_names_resolve_across_packages_and_to_abstract_states()
    {
        var g = GraphRun.Of(
            ("latch.ads", "package Latch with Abstract_State => State is\n   procedure Lock with Global => (Output => State);\nend Latch;\n"),
            ("door.ads", "with Latch;\npackage Door is\n   procedure Poll with Global => (In_Out => Latch.State);\nend Door;\n"));

        Assert.Equal(["var:Latch.State"], g.Targets(GraphEdgeTypes.Writes, "sub:Latch.Lock()"));
        Assert.Equal(["var:Latch.State"], g.Targets(GraphEdgeTypes.Reads, "sub:Door.Poll()"));
        Assert.Equal(["var:Latch.State"], g.Targets(GraphEdgeTypes.Writes, "sub:Door.Poll()"));
    }

    [Fact]
    public void Refined_global_and_refined_state_link_concrete_variables_to_abstract_state()
    {
        var g = GraphRun.Of(
            ("door.ads", "package Door with Abstract_State => (State, Input) is\n   procedure Poll with Global => (In_Out => State, Input => Input);\nend Door;\n"),
            ("door-interfac.ads", "private package Door.Interfac with Abstract_State => (Input with Part_Of => Door.Input) is\nend Door.Interfac;\n"),
            ("door.adb", """
                with Door.Interfac;
                package body Door
                  with Refined_State => (State => (Current, Timeout), Input => Door.Interfac.Input)
                is
                   Current : Integer := 0;
                   Timeout : Integer := 0;
                   procedure Poll with Refined_Global => (Input => (Timeout, Door.Interfac.Input), In_Out => Current) is
                   begin
                      Current := Timeout;
                   end Poll;
                end Door;
                """));

        Assert.Equal(["var:Door.State"], g.Targets(GraphEdgeTypes.ConstituentOf, "var:Door.Current"));
        Assert.Equal(["var:Door.State"], g.Targets(GraphEdgeTypes.ConstituentOf, "var:Door.Timeout"));
        Assert.Equal(["var:Door.Input"], g.Targets(GraphEdgeTypes.ConstituentOf, "var:Door.Interfac.Input"));
        Assert.Equal(["var:Door.Current", "var:Door.Input", "var:Door.Interfac.Input", "var:Door.State", "var:Door.Timeout"],
            g.Targets(GraphEdgeTypes.Reads, "sub:Door.Poll()"));
        Assert.Equal(["var:Door.Current", "var:Door.State"], g.Targets(GraphEdgeTypes.Writes, "sub:Door.Poll()"));
    }

    [Fact]
    public void Depends_becomes_data_flow_from_each_input_to_each_output()
    {
        var g = GraphRun.Of(("q.ads", """
            package Q is
               X, Y, P, R, S, T, U, V : Integer;
               procedure A (N : Integer; M : out Integer)
                 with Global  => (Input => (Y, S, T, U), In_Out => X, Output => (P, R, V)),
                      Depends => (X =>+ Y, (P, R) => (S, T), null => U, V => null, M => N);
            end Q;
            """));

        var flows = g.Edges(GraphEdgeTypes.FlowsTo).Select(e => $"{e.From} -> {e.To}").Order(StringComparer.Ordinal);
        Assert.Equal(
            ["param:Q.A(Integer;Integer)#N -> param:Q.A(Integer;Integer)#M",
             "var:Q.S -> var:Q.P", "var:Q.S -> var:Q.R", "var:Q.T -> var:Q.P", "var:Q.T -> var:Q.R",
             "var:Q.X -> var:Q.X", "var:Q.Y -> var:Q.X"],
            flows);
        Assert.Equal(["sub:Q.A(Integer;Integer)"], Via(g, "var:Q.Y", "var:Q.X"));
    }

    [Fact]
    public void Flow_implied_by_several_contracts_lists_them_all_and_function_results_are_skipped()
    {
        var g = GraphRun.Of(("q.ads", """
            package Q is
               X, Y : Integer;
               procedure A with Global => (Input => X, Output => Y), Depends => (Y => X);
               procedure B with Global => (Input => X, Output => Y), Depends => (Y => X);
               function F return Integer with Global => X, Depends => (F'Result => X);
            end Q;
            """));

        Assert.Equal(["sub:Q.A()", "sub:Q.B()"], Via(g, "var:Q.X", "var:Q.Y"));
        Assert.Single(g.Edges(GraphEdgeTypes.FlowsTo));
    }

    [Fact]
    public void Contract_names_that_resolve_to_nothing_are_diagnostics()
    {
        var g = GraphRun.Of(("q.ads", "package Q is\n   procedure A with Global => (Input => Missing);\nend Q;\n"));

        var unresolved = Assert.Single(g.Graph.Diagnostics.UnresolvedNames);
        Assert.Equal(("q.ads:2:41", "Missing", "no variable of that name in the input"), (unresolved.Site, unresolved.Name, unresolved.Reason));
    }

    [Fact]
    public void Nested_contracts_naming_the_enclosing_subprograms_objects_are_resolved_but_not_state()
    {
        var g = GraphRun.Of(("p.adb", """
            package body P is
               Total : Integer := 0;
               procedure Outer (Limit : Integer) is
                  Valid : Boolean := False;
                  procedure Check
                    with Global  => (Input => (Limit, Total), Output => Valid),
                         Depends => (Valid => (Limit, Total), null => Total)
                  is
                  begin
                     Valid := Total < Limit;
                  end Check;
               begin
                  Check;
               end Outer;
            end P;
            """));

        Assert.Equal(["var:P.Total"], g.Targets(GraphEdgeTypes.Reads, "sub:P.Outer.Check()"));
        Assert.Empty(g.Targets(GraphEdgeTypes.Writes, "sub:P.Outer.Check()"));
        Assert.Empty(g.Graph.Diagnostics.UnresolvedNames);
    }

    [Fact]
    public void Without_a_Global_contract_the_body_gives_reads_and_writes()
    {
        var g = GraphRun.Of(
            ("store.ads", "package Store is\n   Total : Integer := 0;\n   procedure Get (V : out Integer);\nend Store;\n"),
            ("p.adb", """
                with Store;
                package body P is
                   Count : Integer := 0;
                   Limit : constant Integer := 10;
                   Flag  : Boolean := False;
                   procedure Bump (N : Integer) is
                      Count_Local : Integer := Count;
                   begin
                      if Store.Total < Limit and then not Flag then
                         Count := Count_Local + N;
                      end if;
                      Store.Get (Store.Total);
                   end Bump;
                   procedure Shadowed is
                      Count : Integer := 0;
                   begin
                      Count := 1;
                   end Shadowed;
                   procedure Contracted with Global => (Output => Flag) is
                   begin
                      Flag := Count > 0;
                   end Contracted;
                end P;
                """));

        Assert.Equal(["var:P.Count", "var:P.Flag", "var:Store.Total"], g.Targets(GraphEdgeTypes.Reads, "sub:P.Bump(Integer)"));
        Assert.Equal(["var:P.Count", "var:Store.Total"], g.Targets(GraphEdgeTypes.Writes, "sub:P.Bump(Integer)"));
        Assert.Equal("body", Source(g, GraphEdgeTypes.Writes, "sub:P.Bump(Integer)", "var:P.Count"));
        Assert.Empty(g.Targets(GraphEdgeTypes.Writes, "sub:P.Shadowed()"));
        Assert.Equal(["var:P.Flag"], g.Targets(GraphEdgeTypes.Writes, "sub:P.Contracted()"));
        Assert.Empty(g.Targets(GraphEdgeTypes.Reads, "sub:P.Contracted()"));
    }

    [Fact]
    public void Body_reads_of_a_record_component_or_array_element_read_the_variable()
    {
        var g = GraphRun.Of(("p.adb", """
            package body P is
               type R is record F : Integer; end record;
               Rec : R;
               Arr : array (1 .. 3) of Integer;
               procedure Q is
                  X : Integer;
               begin
                  X := Rec.F + Arr (2);
                  Arr (1) := X;
                  Rec.F := X;
               end Q;
            end P;
            """));

        Assert.Equal(["var:P.Arr", "var:P.Rec"], g.Targets(GraphEdgeTypes.Reads, "sub:P.Q()"));
        Assert.Equal(["var:P.Arr", "var:P.Rec"], g.Targets(GraphEdgeTypes.Writes, "sub:P.Q()"));
    }
}
