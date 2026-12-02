using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>Subprograms (RM 6.1, 6.3): one node per subprogram, spec and body merged by full name, like ada2cpg's MethodMergePass.</summary>
public sealed class SubprogramTests
{
    private const string StackSpec = """
        package Stacks is
           type Stack is private;
           procedure Push (S : in out Stack; X : Integer);
           function Size (S : Stack) return Natural;
           procedure Clear (S : out Stack);
        private
           type Stack is null record;
        end Stacks;
        """;

    private const string StackBody = """
        package body Stacks is
           procedure Push (S : in out Stack; X : Integer) is
           begin
              null;
           end Push;

           function Size (S : Stack) return Natural is
           begin
              return 0;
           end Size;
        end Stacks;
        """;

    [Fact]
    public void Spec_and_body_merge_into_one_node_located_at_the_body()
    {
        var g = GraphRun.Of(("stacks.ads", StackSpec), ("stacks.adb", StackBody));

        var push = g.Node("sub:Stacks.Push(Stack;Integer)");
        Assert.Equal("Stacks.Push", push.Str(GraphProps.QName));
        Assert.Equal("Push", push.Str(GraphProps.Name));
        Assert.Equal("procedure", push.Str(GraphProps.Kind));
        Assert.Equal("stacks.adb", push.Str(GraphProps.File));
        Assert.Equal(2, push.Int(GraphProps.Line));
        Assert.Equal(5, push.Int(GraphProps.EndLine));
        Assert.Equal("stacks.ads", push.Str(GraphProps.SpecFile));
        Assert.Equal(3, push.Int(GraphProps.SpecLine));
        Assert.False(push.Bool(GraphProps.IsExternal));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:Stacks", "sub:Stacks.Push(Stack;Integer)"));
    }

    [Fact]
    public void Function_has_its_result_subtype_as_signature()
    {
        var g = GraphRun.Of(("stacks.ads", StackSpec), ("stacks.adb", StackBody));

        var size = g.Node("sub:Stacks.Size(Stack)");
        Assert.Equal("function", size.Str(GraphProps.Kind));
        Assert.Equal("Natural", size.Str(GraphProps.Signature));
        Assert.False(g.Node("sub:Stacks.Push(Stack;Integer)").Has(GraphProps.Signature));
    }

    [Fact]
    public void Declaration_without_body_is_external_and_located_at_the_spec()
    {
        var g = GraphRun.Of(("stacks.ads", StackSpec), ("stacks.adb", StackBody));

        var clear = g.Node("sub:Stacks.Clear(Stack)");
        Assert.True(clear.Bool(GraphProps.IsExternal));
        Assert.Equal("stacks.ads", clear.Str(GraphProps.File));
        Assert.Equal(5, clear.Int(GraphProps.Line));
    }

    [Fact]
    public void Overloads_are_separate_nodes()
    {
        var g = GraphRun.Of(("shapes.ads", """
            package Shapes is
               function Area (S : Integer) return Integer;
               function Area (S : Float) return Float;
            end Shapes;
            """));

        Assert.Equal(["sub:Shapes.Area(Float)", "sub:Shapes.Area(Integer)"], g.Ids(GraphLabels.Subprogram));
    }

    [Fact]
    public void Merge_ignores_case_and_keeps_the_spec_spelling()
    {
        var g = GraphRun.Of(
            ("door.ads", "package Door is\n   procedure Open (D : Natural);\nend Door;\n"),
            ("door.adb", "package body Door is\n   procedure OPEN (d : NATURAL) is\n   begin\n      null;\n   end OPEN;\nend Door;\n"));

        var open = Assert.Single(g.Nodes(GraphLabels.Subprogram));
        Assert.Equal("sub:Door.Open(Natural)", open.Id);
        Assert.Equal("Open", open.Str(GraphProps.Name));
        Assert.Equal("door.adb", open.Str(GraphProps.File));
    }

    [Fact]
    public void Spec_and_body_merge_when_one_qualifies_a_subtype_the_other_does_not()
    {
        // Tokeneer's Crypto spec writes Crypto.ReturnValueT where the body writes ReturnValueT; RM 6.3.1 conformance
        // makes them the same subprogram.
        var g = GraphRun.Of(
            ("crypto.ads", "package Crypto is\n   type ReturnValueT is new Integer;\n   procedure Init (R : out Crypto.ReturnValueT);\nend Crypto;\n"),
            ("crypto.adb", "package body Crypto is\n   procedure Init (R : out ReturnValueT) is\n   begin\n      R := 0;\n   end Init;\nend Crypto;\n"));

        var init = Assert.Single(g.Nodes(GraphLabels.Subprogram));
        Assert.Equal("sub:Crypto.Init(Crypto.ReturnValueT)", init.Id);
        Assert.Equal("crypto.adb", init.Str(GraphProps.File));
        Assert.False(init.Bool(GraphProps.IsExternal));
    }

    [Fact]
    public void Nested_subprogram_is_contained_by_its_enclosing_subprogram()
    {
        var g = GraphRun.Of(("p.adb", """
            package body P is
               procedure Outer is
                  procedure Inner (N : Integer) is
                  begin
                     null;
                  end Inner;
               begin
                  Inner (1);
               end Outer;
            end P;
            """));

        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "sub:P.Outer()", "sub:P.Outer.Inner(Integer)"));
        Assert.False(g.HasEdge(GraphEdgeTypes.Contains, "pkg:P", "sub:P.Outer.Inner(Integer)"));
    }

    [Fact]
    public void Body_stub_and_separate_body_are_one_subprogram_of_the_package()
    {
        var g = GraphRun.Of(
            ("p.adb", "package body P is\n   procedure Q (X : Integer) is separate;\nend P;\n"),
            ("p-q.adb", "separate (P)\nprocedure Q (X : Integer) is\nbegin\n   null;\nend Q;\n"));

        var q = Assert.Single(g.Nodes(GraphLabels.Subprogram));
        Assert.Equal("sub:P.Q(Integer)", q.Id);
        Assert.Equal("p-q.adb", q.Str(GraphProps.File));
        Assert.False(q.Bool(GraphProps.IsExternal));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:P", "sub:P.Q(Integer)"));
    }

    [Fact]
    public void Expression_function_and_null_procedure_are_bodies()
    {
        var g = GraphRun.Of(("p.ads", """
            package P is
               function Twice (X : Integer) return Integer is (2 * X);
               procedure Nothing is null;
            end P;
            """));

        Assert.False(g.Node("sub:P.Twice(Integer)").Bool(GraphProps.IsExternal));
        Assert.False(g.Node("sub:P.Nothing()").Bool(GraphProps.IsExternal));
    }

    [Fact]
    public void Generic_subprogram_is_a_subprogram()
    {
        var g = GraphRun.Of(("swap.ads", "generic\n   type T is private;\nprocedure Swap (A, B : in out T);\n"));

        Assert.True(g.Node("sub:Swap(T;T)").Bool(GraphProps.IsExternal));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "file:swap.ads", "sub:Swap(T;T)"));
    }

    [Fact]
    public void Library_procedure_is_contained_by_its_file()
    {
        var g = GraphRun.Of(("main.adb", "procedure Main is\nbegin\n   null;\nend Main;\n"));

        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "file:main.adb", "sub:Main()"));
    }

    [Fact]
    public void Operator_function_keeps_its_quoted_name()
    {
        var g = GraphRun.Of(("ops.ads", "package Ops is\n   function \"+\" (L, R : Boolean) return Boolean;\nend Ops;\n"));

        Assert.Equal("\"+\"", g.Node("sub:Ops.\"+\"(Boolean;Boolean)").Str(GraphProps.Name));
    }

    [Fact]
    public void Source_hash_is_stable_under_reformatting_and_changes_with_the_code()
    {
        static string Hash(string body) =>
            GraphRun.Of(("p.adb", body)).Node("sub:P.Q()").Str(GraphProps.SourceHash);

        var original = Hash("package body P is\n   procedure Q is\n   begin\n      null;\n   end Q;\nend P;\n");
        var reformatted = Hash("package body P is\n\n   procedure Q is begin null; end Q;\n\nend P;\n");
        var changed = Hash("package body P is\n   procedure Q is\n   begin\n      return;\n   end Q;\nend P;\n");

        Assert.Matches("^[0-9a-f]{64}$", original);
        Assert.Equal(original, reformatted);
        Assert.NotEqual(original, changed);
    }
}
