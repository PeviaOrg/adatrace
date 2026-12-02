using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>Files and packages (RM 7.1, 7.2, 10.1): one Package node per package, whatever files hold it.</summary>
public sealed class PackageTests
{
    private const string DoorSpec = """
        package Door is
           procedure Poll;
        end Door;
        """;

    private const string DoorBody = """
        package body Door is
           procedure Poll is
           begin
              null;
           end Poll;
        end Door;
        """;

    [Fact]
    public void Every_source_file_is_a_File_node_with_hash_and_line_count()
    {
        var g = GraphRun.Of(("door.ads", DoorSpec), ("door.adb", DoorBody));

        Assert.Equal(["file:door.adb", "file:door.ads"], g.Ids(GraphLabels.File));
        var spec = g.Node("file:door.ads");
        Assert.Equal("door.ads", spec.Str(GraphProps.Path));
        Assert.Equal(3, spec.Int(GraphProps.LineCount));
        Assert.Matches("^[0-9a-f]{64}$", spec.Str(GraphProps.Sha256));
        Assert.Equal(0, spec.Int(GraphProps.ErrorCount));
    }

    [Fact]
    public void Spec_and_body_are_one_package_located_at_the_spec()
    {
        var g = GraphRun.Of(("door.ads", DoorSpec), ("door.adb", DoorBody));

        var door = Assert.Single(g.Nodes(GraphLabels.Package));
        Assert.Equal("pkg:Door", door.Id);
        Assert.Equal("Door", door.Str(GraphProps.QName));
        Assert.Equal("door.ads", door.Str(GraphProps.File));
        Assert.Equal(1, door.Int(GraphProps.Line));
        Assert.Equal("door.adb", door.Str(GraphProps.BodyFile));
        Assert.Equal(1, door.Int(GraphProps.BodyLine));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "file:door.ads", "pkg:Door"));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "file:door.adb", "pkg:Door"));
    }

    [Fact]
    public void A_body_without_spec_is_located_at_the_body()
    {
        var g = GraphRun.Of(("door.adb", DoorBody));

        var door = g.Node("pkg:Door");
        Assert.Equal("door.adb", door.Str(GraphProps.File));
        Assert.False(door.Has(GraphProps.BodyFile));
    }

    [Fact]
    public void Child_package_has_a_dotted_name_and_is_contained_by_its_parent()
    {
        var g = GraphRun.Of(
            ("tokeneer.ads", "package Tokeneer is\nend Tokeneer;\n"),
            ("tokeneer-door.ads", "package Tokeneer.Door is\n   X : Integer;\nend Tokeneer.Door;\n"));

        Assert.Equal("Tokeneer.Door", g.Node("pkg:Tokeneer.Door").Str(GraphProps.QName));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:Tokeneer", "pkg:Tokeneer.Door"));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "file:tokeneer-door.ads", "pkg:Tokeneer.Door"));
    }

    [Fact]
    public void Nested_packages_include_their_enclosing_names()
    {
        var g = GraphRun.Of(("outer.ads", """
            package Outer is
               package Inner is
                  package Deepest is
                     procedure P;
                  end Deepest;
               end Inner;
            end Outer;
            """));

        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:Outer", "pkg:Outer.Inner"));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:Outer.Inner", "pkg:Outer.Inner.Deepest"));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:Outer.Inner.Deepest", "sub:Outer.Inner.Deepest.P()"));
        Assert.False(g.HasEdge(GraphEdgeTypes.Contains, "file:outer.ads", "pkg:Outer.Inner"));
    }

    [Fact]
    public void Generic_package_is_marked_generic()
    {
        var g = GraphRun.Of(("stacks.ads", """
            generic
               type Element is private;
            package Stacks is
               procedure Push (E : Element);
            end Stacks;
            """));

        Assert.True(g.Node("pkg:Stacks").Bool(GraphProps.IsGeneric));
        Assert.True(g.HasNode("sub:Stacks.Push(Element)"));
    }

    [Fact]
    public void Package_body_subunit_belongs_to_its_parent()
    {
        var g = GraphRun.Of(
            ("outer.adb", "package body Outer is\n   package body Inner is separate;\nend Outer;\n"),
            ("outer-inner.adb", "separate (Outer)\npackage body Inner is\n   procedure P is\n   begin\n      null;\n   end P;\nend Inner;\n"));

        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:Outer", "pkg:Outer.Inner"));
        Assert.True(g.HasEdge(GraphEdgeTypes.Contains, "pkg:Outer.Inner", "sub:Outer.Inner.P()"));
    }

    [Fact]
    public void Package_names_are_case_insensitive_and_keep_the_spec_spelling()
    {
        var g = GraphRun.Of(("door.ads", DoorSpec), ("door.adb", DoorBody.Replace("package body Door", "package body DOOR").Replace("end Door;", "end DOOR;")));

        Assert.Equal(["pkg:Door"], g.Ids(GraphLabels.Package));
    }

    [Fact]
    public void Spark_mode_and_doc_come_from_the_package_spec()
    {
        var g = GraphRun.Of(("door.ads", """
            ------------------------------------------------------------------
            -- Copyright header, separated by a blank line
            ------------------------------------------------------------------

            ------------------------------------------------------------------
            -- Door
            --
            -- Description:
            --    Provides interface to the portal door.
            ------------------------------------------------------------------
            with Latch;
            package Door
              with SPARK_Mode => On
            is
               procedure Poll;
            end Door;
            """));

        var door = g.Node("pkg:Door");
        Assert.Equal("On", door.Str(GraphProps.SparkMode));
        Assert.Equal("Door\n\nDescription:\n   Provides interface to the portal door.", door.Str(GraphProps.Doc));
    }
}
