using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>CALLS (RM 6.4): one edge per caller and callee, listing every call site; never guessed.</summary>
public sealed class CallTests
{
    private static GraphRun Body(string declarations, string statements, params (string, string)[] more) =>
        GraphRun.Of([("p.adb", $"package body P is\n{declarations}\n   procedure Main is\n   begin\n{statements}\n   end Main;\nend P;\n"), .. more]);

    private const string Main = "sub:P.Main()";

    private static IEnumerable<string> Callees(GraphRun g, string caller = Main) => g.Targets(GraphEdgeTypes.Calls, caller);

    private static IReadOnlyList<string> Sites(GraphRun g, string from, string to) =>
        (IReadOnlyList<string>)g.Graph.Edges.Single(e => e.Type == GraphEdgeTypes.Calls && e.From == from && e.To == to).Props[GraphProps.Sites];

    [Fact]
    public void Procedure_call_is_an_edge_with_every_site_in_order()
    {
        var g = Body("   procedure Log is begin null; end Log;", "      Log;\n      Log;");

        Assert.Equal(["sub:P.Log()"], Callees(g));
        Assert.Equal(["p.adb:5:7", "p.adb:6:7"], Sites(g, Main, "sub:P.Log()"));
    }

    [Fact]
    public void Calls_through_with_and_use_clauses_and_expanded_names()
    {
        var latch = ("latch.ads", "package Latch is\n   procedure Lock;\n   function IsLocked return Boolean;\nend Latch;\n");
        var g = GraphRun.Of(latch, ("door.adb", """
            with Latch; use Latch;
            procedure Door is
               B : Boolean;
            begin
               Latch.Lock;
               Lock;
               B := Latch.IsLocked and IsLocked;
            end Door;
            """));

        Assert.Equal(["sub:Latch.IsLocked()", "sub:Latch.Lock()"], g.Targets(GraphEdgeTypes.Calls, "sub:Door()"));
        Assert.Equal(["door.adb:5:4", "door.adb:6:4"], Sites(g, "sub:Door()", "sub:Latch.Lock()"));
        Assert.Equal(["door.adb:7:9", "door.adb:7:28"], Sites(g, "sub:Door()", "sub:Latch.IsLocked()"));
    }

    [Fact]
    public void Function_calls_in_expressions_with_and_without_parentheses()
    {
        var g = Body("""
               function Twice (N : Integer) return Integer is (2 * N);
               function Zero return Integer is (0);
               X : Integer;
            """, "      X := Twice (Zero) + Zero;\n      if Twice (X) > 0 then\n         null;\n      end if;");

        Assert.Equal(["sub:P.Twice(Integer)", "sub:P.Zero()"], Callees(g));
        Assert.Equal(["p.adb:7:12", "p.adb:8:10"], Sites(g, Main, "sub:P.Twice(Integer)"));
        Assert.Equal(["p.adb:7:19", "p.adb:7:27"], Sites(g, Main, "sub:P.Zero()"));
    }

    [Fact]
    public void Calls_under_not_and_abs_are_calls_and_attribute_prefixes_are_not()
    {
        var g = Body("""
               function Ready return Boolean is (True);
               function Size return Integer is (1);
               B : Boolean;
            """, "      B := not Ready and abs Size > 0;\n      B := Ready'Address = Ready'Address;");

        Assert.Equal(["p.adb:7:16"], Sites(g, Main, "sub:P.Ready()"));
        Assert.Equal(["p.adb:7:30"], Sites(g, Main, "sub:P.Size()"));
    }

    [Fact]
    public void Overloads_are_chosen_by_arity_named_arguments_and_defaults()
    {
        var g = Body("""
               procedure Put (N : Integer) is begin null; end Put;
               procedure Put (A, B : Integer) is begin null; end Put;
               procedure Show (S : String; Width : Natural := 0) is begin null; end Show;
               procedure Show (N : Integer; Base : Natural) is begin null; end Show;
            """, "      Put (1);\n      Put (1, 2);\n      Show (\"x\");\n      Show (N => 1, Base => 10);");

        Assert.Equal(["p.adb:8:7"], Sites(g, Main, "sub:P.Put(Integer)"));
        Assert.Equal(["p.adb:9:7"], Sites(g, Main, "sub:P.Put(Integer;Integer)"));
        Assert.Equal(["p.adb:10:7"], Sites(g, Main, "sub:P.Show(String;Natural)"));
        Assert.Equal(["p.adb:11:7"], Sites(g, Main, "sub:P.Show(Integer;Natural)"));
        Assert.Empty(g.Graph.Diagnostics.AmbiguousCalls);
    }

    [Fact]
    public void Calls_that_arity_cannot_decide_are_ambiguous_and_get_no_edge()
    {
        var g = Body("""
               procedure Put (N : Integer) is begin null; end Put;
               procedure Put (S : String) is begin null; end Put;
            """, "      Put (1);");

        Assert.Empty(Callees(g));
        var ambiguous = Assert.Single(g.Graph.Diagnostics.AmbiguousCalls);
        Assert.Equal("p.adb:6:7", ambiguous.Site);
        Assert.Equal("Put", ambiguous.Name);
        Assert.Equal(["sub:P.Put(Integer)", "sub:P.Put(String)"], ambiguous.Candidates);
    }

    [Fact]
    public void Procedure_statements_call_procedures_and_expressions_call_functions()
    {
        // Same arity, so only the kind of call tells them apart.
        var g = Body("""
               procedure Reset (N : Integer) is begin null; end Reset;
               function Reset (S : String) return Boolean is (True);
               B : Boolean;
            """, "      Reset (1);\n      B := Reset (\"x\");");

        Assert.Equal(["p.adb:7:7"], Sites(g, Main, "sub:P.Reset(Integer)"));
        Assert.Equal(["p.adb:8:12"], Sites(g, Main, "sub:P.Reset(String)"));
        Assert.Empty(g.Graph.Diagnostics.AmbiguousCalls);
    }

    [Fact]
    public void Indexing_type_conversions_and_attributes_are_not_calls()
    {
        var g = Body("""
               type Count is range 0 .. 10;
               function Buffer (I : Integer) return Integer is (I);
               X : Integer;
            """, """
                  declare
                     Buffer : array (1 .. 3) of Integer := (others => 0);
                     C : Count;
                  begin
                     X := Buffer (1);
                     C := Count (X);
                     X := Integer (C) + Character'Pos ('a');
                     Character'Write (null, 'a');
                  end;
            """);

        Assert.Empty(Callees(g));
        Assert.Empty(g.Graph.Diagnostics.UnresolvedCalls);
        Assert.Empty(g.Graph.Diagnostics.AmbiguousCalls);
    }

    [Fact]
    public void Local_objects_hide_subprograms_of_the_same_name()
    {
        var g = Body("   function Buffer (I : Integer) return Integer is (I);\n   X : Integer;",
            "      null;\n   end Main;\n   procedure Other is\n      Buffer : array (1 .. 3) of Integer := (others => 0);\n   begin\n      X := Buffer (1);");

        Assert.Empty(g.Targets(GraphEdgeTypes.Calls, "sub:P.Other()"));
    }

    [Fact]
    public void Calls_outside_the_input_are_reported_with_a_reason()
    {
        var g = GraphRun.Of(("main.adb", """
            with Ada.Text_IO;
            with Ada.Unchecked_Conversion;
            procedure Main is
               function To_Int is new Ada.Unchecked_Conversion (Character, Integer);
               N : Integer;
            begin
               Ada.Text_IO.Put_Line ("hi");
               N := To_Int ('x');
               Missing (N);
            end Main;
            """));

        Assert.Empty(g.Edges(GraphEdgeTypes.Calls));
        Assert.Equal(
            [("main.adb:7:4", "Ada.Text_IO.Put_Line", "unit Ada.Text_IO is not in the input"),
             ("main.adb:8:9", "To_Int", "instance of Ada.Unchecked_Conversion, a generic not in the input"),
             ("main.adb:9:4", "Missing", "no declaration found")],
            g.Graph.Diagnostics.UnresolvedCalls.Select(u => (u.Site, u.Name, u.Reason)));
    }

    [Fact]
    public void Calls_to_generic_formal_subprograms_say_they_are_bound_at_instantiation()
    {
        var g = GraphRun.Of(
            ("stacks.ads", """
                generic
                   type Element is private;
                   Capacity : Positive := 100;
                   with function Image (E : Element) return String is <>;
                package Stacks is
                   generic
                      with procedure Visit (E : Element);
                   procedure Iterate (E : Element);
                end Stacks;
                """),
            ("stacks.adb", """
                package body Stacks is
                   procedure Iterate (E : Element) is
                      S : String := Image (E);
                      N : Positive := Capacity;
                   begin
                      Visit (Element (E));
                   end Iterate;
                end Stacks;
                """));

        Assert.Empty(g.Edges(GraphEdgeTypes.Calls));
        Assert.Equal(
            [("stacks.adb:3:21", "Image", "generic formal subprogram, bound at instantiation"),
             ("stacks.adb:6:7", "Visit", "generic formal subprogram, bound at instantiation")],
            g.Graph.Diagnostics.UnresolvedCalls.Select(u => (u.Site, u.Name, u.Reason)));
    }

    [Fact]
    public void Components_and_slices_of_indexed_tables_are_not_calls()
    {
        var g = Body("""
               type Entry is record Text : String (1 .. 4); end record;
               Table : constant array (1 .. 2) of Entry := (others => (Text => "abcd"));
               S : String (1 .. 2);
            """, "      S := Table (1).Text (1 .. 2);\n      if Table (2).Text (1) = 'a' then\n         null;\n      end if;");

        Assert.Empty(Callees(g));
        Assert.Empty(g.Graph.Diagnostics.UnresolvedCalls);
    }

    [Fact]
    public void Calls_into_tasks_and_protected_units_say_they_are_not_mapped()
    {
        var g = Body("""
               protected Store is
                  procedure Refresh;
               end Store;
               protected body Store is
                  procedure Refresh is begin null; end Refresh;
               end Store;
               task Reader is
                  entry Start;
               end Reader;
               task body Reader is begin accept Start; end Reader;
            """, "      Store.Refresh;\n      Reader.Start;");

        Assert.Equal(
            [("p.adb:14:7", "Store.Refresh", "operation of task or protected unit Store, which ada-graph does not map"),
             ("p.adb:15:7", "Reader.Start", "operation of task or protected unit Reader, which ada-graph does not map")],
            g.Graph.Diagnostics.UnresolvedCalls.Select(u => (u.Site, u.Name, u.Reason)));
    }

    [Fact]
    public void Calls_in_contracts_pragmas_and_package_elaboration_are_not_edges()
    {
        var g = GraphRun.Of(("p.adb", """
            package body P is
               function Ok (N : Integer) return Boolean is (N > 0);
               procedure Q (N : Integer)
                 with Pre => Ok (N)
               is
               begin
                  pragma Assert (Ok (N));
                  null;
               end Q;
               X : Boolean := Ok (1);
            begin
               X := Ok (2);
            end P;
            """));

        Assert.Empty(g.Edges(GraphEdgeTypes.Calls));
    }

    [Fact]
    public void Nested_subprogram_is_the_caller_of_its_own_calls()
    {
        var g = Body("   procedure Log is begin null; end Log;",
            "      null;\n   end Main;\n   procedure Outer is\n      procedure Inner is\n      begin\n         Log;\n      end Inner;\n   begin\n      Inner;");

        Assert.Equal(["sub:P.Log()"], g.Targets(GraphEdgeTypes.Calls, "sub:P.Outer.Inner()"));
        Assert.Equal(["sub:P.Outer.Inner()"], g.Targets(GraphEdgeTypes.Calls, "sub:P.Outer()"));
    }

    [Fact]
    public void Nearest_declaration_wins_over_a_use_visible_one()
    {
        var g = GraphRun.Of(
            ("log.ads", "package Log is\n   procedure Write;\nend Log;\n"),
            ("main.adb", "with Log; use Log;\nprocedure Main is\n   procedure Write is\n   begin\n      null;\n   end Write;\nbegin\n   Write;\nend Main;\n"));

        Assert.Equal(["sub:Main.Write()"], g.Targets(GraphEdgeTypes.Calls, "sub:Main()"));
        Assert.Empty(g.Graph.Diagnostics.AmbiguousCalls);
    }

    [Fact]
    public void Call_through_an_instance_reaches_the_generic()
    {
        var g = GraphRun.Of(
            ("stacks.ads", "generic\n   type T is private;\npackage Stacks is\n   procedure Push (X : T);\nend Stacks;\n"),
            ("main.adb", "with Stacks;\nprocedure Main is\n   package Int_Stacks is new Stacks (Integer);\nbegin\n   Int_Stacks.Push (1);\nend Main;\n"));

        Assert.Equal(["sub:Stacks.Push(T)"], g.Targets(GraphEdgeTypes.Calls, "sub:Main()"));
    }

    [Fact]
    public void Named_argument_values_are_calls_but_their_names_are_not()
    {
        var g = Body("""
               function Width return Natural is (3);
               procedure Show (Width : Natural) is begin null; end Show;
            """, "      Show (Width => Width);");

        Assert.Equal(["p.adb:6:7"], Sites(g, Main, "sub:P.Show(Natural)"));
        Assert.Equal(["p.adb:6:22"], Sites(g, Main, "sub:P.Width()"));
    }
}
