using AdaAstgen.Tests;
using AdaGraph.Build;
using AdaGraph.Input;
using AdaGraph.Resolve;

namespace AdaGraph.Tests;

/// <summary>Resolves names in inline Ada at a site given by file, line and a token on that line.</summary>
internal sealed class ScopeRun
{
    private readonly AstRun _run;
    private readonly Analysis _analysis;

    private ScopeRun(AstRun run, Analysis analysis)
    {
        _run = run;
        _analysis = analysis;
    }

    public static ScopeRun Of(params (string Name, string Text)[] sources)
    {
        using var dir = new TempDirectory();
        foreach (var (name, text) in sources) dir.Write(Path.Combine("src", name), text);
        var astgen = AstgenRun.Execute(dir.Combine("src"), "-o", dir.Combine("out"));
        Assert.True(astgen.ExitCode == 0, "ada-astgen: " + astgen.Stderr);
        var run = AstReader.Read(astgen.OutputDir);
        return new ScopeRun(run, GraphBuilder.Analyze(run));
    }

    /// <summary>Resolves <paramref name="name"/> as written at the first <paramref name="token"/> on <paramref name="line"/>.</summary>
    public IReadOnlyList<Candidate> Resolve(string file, int line, string token, string name)
    {
        var site = _run.Files.Single(f => f.Path == file).Root.Descendants()
            .First(n => n.IsLeaf && n.Start.Line == line && n.Text == token);
        return _analysis.Scopes.Resolve(name, site);
    }

    /// <summary>The ids of the candidates, nearest first.</summary>
    public IEnumerable<string> Ids(string file, int line, string token, string name) =>
        Resolve(file, line, token, name).Select(c => c.Entity.Id);
}

/// <summary>Visibility (RM 8): what a name means at a place in the code. Used by CALLS (3.3) and contract names (3.4).</summary>
public sealed class ScopeTests
{
    private const string DoorSpec = """
        package Door
          with Abstract_State => State
        is
           procedure Open;
           procedure Close;
        end Door;
        """;

    private const string DoorBody = """
        package body Door is
           Current : Integer := 0;
           procedure Helper (N : Integer) is
              procedure Inner is
              begin
                 null;
              end Inner;
           begin
              Inner;
              Current := N;
           end Helper;
           procedure Open is
           begin
              Helper (1);
              Close;
           end Open;
           procedure Close is
           begin
              null;
           end Close;
        end Door;
        """;

    private static ScopeRun Door(params (string, string)[] more) => ScopeRun.Of([("door.ads", DoorSpec), ("door.adb", DoorBody), .. more]);

    [Fact]
    public void Body_sees_its_own_declarations_and_the_spec()
    {
        var s = Door();

        Assert.Equal(["sub:Door.Helper(Integer)"], s.Ids("door.adb", 14, "Helper", "Helper"));
        Assert.Equal(["sub:Door.Close()"], s.Ids("door.adb", 15, "Close", "Close"));
        Assert.Equal(["var:Door.State"], s.Ids("door.adb", 15, "Close", "State"));
        Assert.Equal(["var:Door.Current"], s.Ids("door.adb", 10, "Current", "Current"));
    }

    [Fact]
    public void Nested_subprograms_and_parameters_are_visible_inside_their_subprogram_only()
    {
        var s = Door();

        Assert.Equal(["sub:Door.Helper.Inner()"], s.Ids("door.adb", 9, "Inner", "Inner"));
        Assert.Equal(["param:Door.Helper(Integer)#N"], s.Ids("door.adb", 10, "Current", "N"));
        Assert.Empty(s.Ids("door.adb", 14, "Helper", "Inner"));
        Assert.Empty(s.Ids("door.adb", 14, "Helper", "N"));
    }

    [Fact]
    public void Names_are_case_insensitive()
    {
        Assert.Equal(["sub:Door.Helper(Integer)"], Door().Ids("door.adb", 14, "Helper", "HELPER"));
    }

    [Fact]
    public void Expanded_names_go_through_a_withed_package()
    {
        var s = Door(("main.adb", "with Door;\nprocedure Main is\nbegin\n   Door.Open;\nend Main;\n"));

        Assert.Equal(["sub:Door.Open()"], s.Ids("main.adb", 4, "Door", "Door.Open"));
        Assert.Equal(["var:Door.State"], s.Ids("main.adb", 4, "Door", "Door.State"));
        Assert.Empty(s.Ids("main.adb", 4, "Door", "Open"));
    }

    [Fact]
    public void A_package_is_not_visible_without_a_with_clause()
    {
        var s = Door(("main.adb", "procedure Main is\nbegin\n   Door.Open;\nend Main;\n"));

        Assert.Empty(s.Ids("main.adb", 3, "Door", "Door.Open"));
    }

    [Fact]
    public void Use_clause_makes_declarations_directly_visible()
    {
        var s = Door(
            ("main.adb", "with Door; use Door;\nprocedure Main is\nbegin\n   Open;\nend Main;\n"),
            ("other.adb", "with Door;\nprocedure Other is\n   use Door;\nbegin\n   Close;\nend Other;\n"));

        Assert.Equal(["sub:Door.Open()"], s.Ids("main.adb", 4, "Open", "Open"));
        Assert.Equal(["sub:Door.Close()"], s.Ids("other.adb", 5, "Close", "Close"));
    }

    [Fact]
    public void Direct_visibility_is_nearer_than_use_visibility()
    {
        var s = Door(("main.adb", "with Door; use Door;\nprocedure Main is\n   procedure Open is\n   begin\n      null;\n   end Open;\nbegin\n   Open;\nend Main;\n"));

        var candidates = s.Resolve("main.adb", 8, "Open", "Open");
        Assert.Equal(["sub:Main.Open()", "sub:Door.Open()"], candidates.Select(c => c.Entity.Id));
        Assert.True(candidates[0].Distance < candidates[1].Distance);
    }

    [Fact]
    public void The_with_clauses_of_a_spec_apply_to_its_body()
    {
        var s = Door(
            ("panel.ads", "with Door;\npackage Panel is\n   procedure Press;\nend Panel;\n"),
            ("panel.adb", "package body Panel is\n   procedure Press is\n   begin\n      Door.Open;\n   end Press;\nend Panel;\n"));

        Assert.Equal(["sub:Door.Open()"], s.Ids("panel.adb", 4, "Door", "Door.Open"));
    }

    [Fact]
    public void Child_unit_sees_its_parents_declarations_and_the_parent_sees_a_withed_child()
    {
        var s = Door(
            ("door-interfac.ads", "package Door.Interfac is\n   procedure Poll;\nend Door.Interfac;\n"),
            ("door-interfac.adb", "package body Door.Interfac is\n   procedure Poll is\n   begin\n      Open;\n   end Poll;\nend Door.Interfac;\n"),
            ("door-extra.adb", "with Door.Interfac;\nprocedure Door.Extra is\nbegin\n   Interfac.Poll;\n   Door.Interfac.Poll;\nend Door.Extra;\n"));

        Assert.Equal(["sub:Door.Open()"], s.Ids("door-interfac.adb", 4, "Open", "Open"));
        Assert.Equal(["var:Door.State"], s.Ids("door-interfac.adb", 4, "Open", "State"));
        Assert.Equal(["sub:Door.Interfac.Poll()"], s.Ids("door-extra.adb", 4, "Interfac", "Interfac.Poll"));
        Assert.Equal(["sub:Door.Interfac.Poll()"], s.Ids("door-extra.adb", 5, "Door", "Door.Interfac.Poll"));
    }

    [Fact]
    public void Overloads_are_all_candidates_with_their_profiles()
    {
        var s = ScopeRun.Of(("log.adb", """
            package body Log is
               procedure Put (S : String) is begin null; end Put;
               procedure Put (N : Integer; Width : Natural := 0) is begin null; end Put;
               procedure Run is
               begin
                  Put (1);
               end Run;
            end Log;
            """));

        var candidates = s.Resolve("log.adb", 6, "Put", "Put");
        Assert.Equal(["sub:Log.Put(Integer;Natural)", "sub:Log.Put(String)"], candidates.Select(c => c.Entity.Id).Order(StringComparer.Ordinal));
        var withDefault = candidates.Single(c => c.Entity.Id == "sub:Log.Put(Integer;Natural)").Entity.Parameters!;
        Assert.Equal([false, true], withDefault.Select(p => p.HasDefault));
    }

    [Fact]
    public void Local_objects_hide_outer_subprograms_of_the_same_name()
    {
        var s = ScopeRun.Of(("p.adb", """
            package body P is
               function Buffer (I : Integer) return Integer is (I);
               procedure Q is
                  Buffer : array (1 .. 3) of Integer := (others => 0);
               begin
                  Buffer (1) := 2;
               end Q;
            end P;
            """));

        var nearest = s.Resolve("p.adb", 6, "Buffer", "Buffer")[0];
        Assert.Equal(EntityKind.Local, nearest.Entity.Kind);
    }

    [Fact]
    public void Selected_component_of_a_variable_resolves_to_the_variable()
    {
        var s = ScopeRun.Of(("p.adb", """
            package body P is
               type R is record F : Integer; end record;
               Rec : R;
               procedure Q is
               begin
                  Rec.F := 1;
               end Q;
            end P;
            """));

        var candidate = Assert.Single(s.Resolve("p.adb", 6, "Rec", "Rec.F"));
        Assert.Equal("var:P.Rec", candidate.Entity.Id);
        Assert.True(candidate.IsSelectedComponent);
    }

    [Fact]
    public void Renamings_resolve_to_what_they_rename()
    {
        var s = Door(("main.adb", """
            with Door;
            procedure Main is
               package D renames Door;
               procedure Shut renames Door.Close;
            begin
               D.Open;
               Shut;
            end Main;
            """));

        Assert.Equal(["sub:Door.Open()"], s.Ids("main.adb", 6, "D", "D.Open"));
        Assert.Equal(["sub:Door.Close()"], s.Ids("main.adb", 7, "Shut", "Shut"));
    }

    [Fact]
    public void Instance_of_a_generic_in_the_input_resolves_into_the_generic()
    {
        var s = ScopeRun.Of(
            ("stacks.ads", "generic\n   type T is private;\npackage Stacks is\n   procedure Push (X : T);\nend Stacks;\n"),
            ("main.adb", "with Stacks;\nprocedure Main is\n   package Int_Stacks is new Stacks (Integer);\nbegin\n   Int_Stacks.Push (1);\nend Main;\n"));

        var candidate = Assert.Single(s.Resolve("main.adb", 5, "Int_Stacks", "Int_Stacks.Push"));
        Assert.Equal("sub:Stacks.Push(T)", candidate.Entity.Id);
        Assert.True(candidate.ViaInstance);
    }

    [Fact]
    public void Names_outside_the_input_say_why()
    {
        var s = ScopeRun.Of(("main.adb", """
            with Ada.Text_IO;
            with Ada.Unchecked_Conversion;
            procedure Main is
               function To_Int is new Ada.Unchecked_Conversion (Character, Integer);
            begin
               Ada.Text_IO.Put_Line (Integer'Image (To_Int ('x')));
            end Main;
            """));

        var put = Assert.Single(s.Resolve("main.adb", 6, "Ada", "Ada.Text_IO.Put_Line"));
        Assert.Equal(EntityKind.ExternalUnit, put.Entity.Kind);
        Assert.Equal("Ada.Text_IO", put.Entity.QName);
        var instance = Assert.Single(s.Resolve("main.adb", 6, "Ada", "To_Int"));
        Assert.Equal(EntityKind.Instance, instance.Entity.Kind);
        Assert.Equal("Ada.Unchecked_Conversion", instance.Entity.Target);
        Assert.Empty(s.Resolve("main.adb", 6, "Ada", "Integer"));
    }
}
