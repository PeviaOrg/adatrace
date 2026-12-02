using AdaAstgen.Tests;
using AdaTrace.Spec.Documents;

namespace AdaTrace.Spec.Tests;

/// <summary>The System Test Specification (63_1) and the fault log (6_0).</summary>
public sealed class TestAndFaultReaderTests
{
    private static string Doc(string name) => Path.Combine(RepoPaths.Root, "data", "tokeneer", "docs", name);

    private static readonly Lazy<IReadOnlyList<SystemTestText>> Tests = new(() => SystemTestReader.Read(Doc("63_1.pdf")));
    private static readonly Lazy<IReadOnlyList<ProblemReportText>> Faults = new(() => FaultLogReader.Read(Doc("6_0_FaultLog.pdf")));

    [Fact]
    public void System_tests_have_their_id_name_design_units_and_purpose()
    {
        var tests = Tests.Value;

        Assert.Equal(33, tests.Count);
        var enrolment = tests[0];
        Assert.Equal("ST.Enrolment.1.FailedBadData1", enrolment.Id);
        Assert.Equal("Enrolment 1", enrolment.Name);
        Assert.Equal(
            ["FD.TIS.TISStartup", "FD.Enclave.TISEnrolOp", "FD.Enclave.RequestEnrolment", "FD.Enclave.ReadEnrolmentFloppy",
             "FD.Enclave.ValidateEnrolmentDataFail", "FD.Enclave.WaitingFloppyRemoval", "FD.Enclave.FailedEnrolFloppyRemoved",
             "FD.AuditLog.LogChange"],
            enrolment.DesignUnits);
        Assert.Equal("Start an un-enrolled TIS and attempt enrolment with faulty enrolment data. The faulty enrolment data consists of " +
                     "insufficient certificates.", enrolment.Purpose);
    }

    [Fact]
    public void Every_test_traces_to_the_formal_design()
    {
        var tests = Tests.Value;

        Assert.All(tests, t => Assert.StartsWith("ST.", t.Id));
        Assert.All(tests, t => Assert.NotEmpty(t.DesignUnits));
        Assert.All(tests, t => Assert.False(string.IsNullOrWhiteSpace(t.Purpose), t.Name));
        Assert.Equal(33, tests.Select(t => t.Id).Distinct().Count());
        Assert.Equal(63, tests.SelectMany(t => t.DesignUnits).Distinct().Count()); // counted independently during validation
    }

    [Fact]
    public void Fault_log_has_all_54_reports_with_dates_classification_and_status()
    {
        var faults = Faults.Value;

        Assert.Equal(Enumerable.Range(1, 54), faults.Select(f => f.Number));
        var getRole = faults.Single(f => f.Number == 14);
        Assert.Equal("Error in AdminToken.GetRole", getRole.Title);
        Assert.Equal("17/07/2003", getRole.Raised);
        Assert.Equal("17/07/2003", getRole.Investigated);
        Assert.Equal("minor", getRole.Classification);
        Assert.Equal("closed", getRole.Status);
        Assert.Equal("no fault", faults.Single(f => f.Number == 51).Classification);
        Assert.Equal("interfaces", faults.Single(f => f.Number == 49).Classification);
    }

    [Fact]
    public void A_title_set_on_its_own_line_belongs_to_the_row_below_it()
    {
        Assert.Equal("Error in AddElementsToCurrentFile", Faults.Value.Single(f => f.Number == 8).Title);
        Assert.All(Faults.Value, f => Assert.False(string.IsNullOrWhiteSpace(f.Title), f.Number.ToString()));
    }
}
