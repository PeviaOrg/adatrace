using AdaAstgen.Tests;
using AdaTrace.Spec.Documents;

namespace AdaTrace.Spec.Tests;

/// <summary>The formal specification and design (Z in LaTeX): traceunit blocks, their traceto links and their prose.</summary>
public sealed class ZTraceReaderTests
{
    private static string Docs => Path.Combine(RepoPaths.Root, "data", "tokeneer", "docs");

    private const string Sample = """
        %----------------------------------------------------------------------
        \section{User Token Tears}
        %----------------------------------------------------------------------
        \begin{traceunit}{FD.UserEntry.UserTokenTorn}
        \traceto{FS.UserEntry.UserTokenTorn}
        \traceto{FDP\_RIP.2.1}
        \end{traceunit}

        During the operation the user may tear his \emph{token} from the reader
        prematurely. % an editor's comment
        If $UserTokenTorn$ holds, the operation~ends.

        \begin{schema}{UserTokenTornC}
                UserEntryContextC
        \end{schema}

        \subsection{Untraced}
        \begin{traceunit}{FD.Enclave.ResetScreenMessage}
        \end{traceunit}
        """;

    [Fact]
    public void Reads_units_with_their_links_section_and_prose()
    {
        var units = ZTraceReader.Read("50_1_UserEntry.tex", Sample);

        var torn = units[0];
        Assert.Equal("FD.UserEntry.UserTokenTorn", torn.UnitId);
        Assert.Equal(4, torn.Line);
        Assert.Equal("User Token Tears", torn.Section);
        Assert.Equal([("FS.UserEntry.UserTokenTorn", 5), ("FDP_RIP.2.1", 6)], torn.TraceTo.Select(t => (t.Target, t.Line)));
        Assert.Equal("During the operation the user may tear his token from the reader prematurely. If UserTokenTorn holds, the operation ends.",
            torn.Description);
    }

    [Fact]
    public void A_unit_without_links_or_prose_is_still_a_unit()
    {
        var reset = ZTraceReader.Read("50_1_UserEntry.tex", Sample)[1];

        Assert.Equal("FD.Enclave.ResetScreenMessage", reset.UnitId);
        Assert.Equal("Untraced", reset.Section);
        Assert.Empty(reset.TraceTo);
        Assert.Null(reset.Description);
    }

    [Fact]
    public void Tokeneer_formal_design_and_specification_have_the_documented_number_of_units()
    {
        // Counted independently while validating the data (docs/tokeneer-spec-validation.md in joern-ada).
        var design = ZTraceReader.ReadDirectory(Path.Combine(Docs, "50_1_Formal_Design"));
        var spec = ZTraceReader.ReadDirectory(Path.Combine(Docs, "41_2_Formal_Functional_Specification"));

        Assert.Equal(167, design.Count);
        Assert.Equal(132, design.Count(u => u.TraceTo.Count > 0));
        Assert.Equal(115, spec.Count);
        Assert.Equal(57, spec.Count(u => u.TraceTo.Count > 0));
        Assert.All(design, u => Assert.StartsWith("FD.", u.UnitId));
        Assert.All(spec, u => Assert.StartsWith("FS.", u.UnitId));
        Assert.True(design.Count(u => u.Description is not null) > 100, "most design units are explained in prose");
    }
}
