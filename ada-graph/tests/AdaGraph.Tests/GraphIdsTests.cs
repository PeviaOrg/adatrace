using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>Ids follow the formats in docs/schema/graph-v1.md, "Names and ids".</summary>
public sealed class GraphIdsTests
{
    [Fact]
    public void Ids_have_the_documented_prefixes()
    {
        Assert.Equal("file:sub/door.adb", GraphIds.File("sub/door.adb"));
        Assert.Equal("pkg:Tokeneer.Door", GraphIds.Package("Tokeneer.Door"));
        Assert.Equal("sub:Stacks.Push(Stack;Element)", GraphIds.Subprogram("Stacks.Push(Stack;Element)"));
        Assert.Equal("param:Stacks.Push(Stack;Element)#Item", GraphIds.Parameter("Stacks.Push(Stack;Element)", "Item"));
        Assert.Equal("var:Door.State", GraphIds.Variable("Door.State"));
        Assert.Equal("type:Door.T", GraphIds.TypeDecl("Door.T"));
    }

    [Fact]
    public void Subprogram_full_name_lists_parameter_subtypes_as_written()
    {
        Assert.Equal("Stacks.Push(Stack;Element)", GraphIds.SubprogramFullName("Stacks.Push", ["Stack", "Element"]));
        Assert.Equal("Main()", GraphIds.SubprogramFullName("Main", []));
    }

    [Fact]
    public void Site_is_path_line_and_column()
    {
        Assert.Equal("door.adb:12:7", GraphIds.Site("door.adb", 12, 7));
    }

    [Fact]
    public void Names_differing_only_in_case_have_the_same_key()
    {
        // RM 2.3: identifiers are case-insensitive, so the spec's Door.Open and the body's DOOR.open are one entity.
        Assert.Equal(GraphIds.NameKey("Door.Open"), GraphIds.NameKey("DOOR.open"));
        Assert.NotEqual(GraphIds.NameKey("Door.Open"), GraphIds.NameKey("Door.Opens"));
    }
}
