using AdaAstgen.Tests;
using AdaTrace.Spec.Documents;

namespace AdaTrace.Spec.Tests;

/// <summary>Requirements with their text: the SRS scenarios (41_1) and the Protection Profile's SFR elements (31_2).</summary>
public sealed class RequirementReaderTests
{
    private static string Doc(string name) => Path.Combine(RepoPaths.Root, "data", "tokeneer", "docs", name);

    private static readonly Lazy<SrsResult> Srs = new(() => SrsReader.Read(Doc("41_1.pdf")));
    private static readonly Lazy<IReadOnlyList<RequirementText>> Sfrs = new(() => ProtectionProfileReader.Read(Doc("31_2.pdf")));

    [Fact]
    public void Srs_has_every_condition_once_and_reports_the_two_duplicate_definitions()
    {
        var srs = Srs.Value;

        Assert.Equal(127, srs.Conditions.Count);
        Assert.Equal(127, srs.Conditions.Select(c => c.Id).Distinct().Count());
        Assert.Equal(["ScGainInitial.Suc.PersistCerts", "ScLogOn.Ass.ValidAdmin"], srs.Duplicates.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Srs_conditions_carry_their_text_and_category()
    {
        var byId = Srs.Value.Conditions.ToDictionary(c => c.Id);

        Assert.Equal("The ID Station has valid start-up data.", byId["ScGainInitial.Ass.ValidStart"].Text);
        Assert.Equal("Assumptions", byId["ScGainInitial.Ass.ValidStart"].Category);
        Assert.Equal("The ID Station is quiescent (no other access attempts, configuration changes or start-up activities are in progress).",
            byId["ScGainInitial.Ass.Quiescent"].Text);
        Assert.Equal("The User is outside the enclave; the door is closed and locked.", byId["ScGainInitial.Ass.Secure"].Text); // after a page break
        Assert.StartsWith("The card inserted by the User contains a current, valid Authorisation Certificate", byId["ScGainInitial.Suc.GoodAC"].Text);
        Assert.Contains("security level", byId["ScGainInitial.Suc.GoodAC"].Text);
        Assert.Equal("Success End-conditions", byId["ScGainInitial.Suc.GoodAC"].Category);
        Assert.All(byId.Values, c => Assert.False(string.IsNullOrWhiteSpace(c.Text), c.Id));
        Assert.All(byId.Values, c => Assert.DoesNotContain("Page ", c.Text));
    }

    [Fact]
    public void Srs_scenarios_have_their_headings_as_titles()
    {
        var scenarios = Srs.Value.Scenarios.ToDictionary(s => s.Id);

        Assert.Equal(12, scenarios.Count);
        Assert.Equal("User gains allowed initial access to Enclave", scenarios["ScGainInitial"].Text);
        Assert.Equal("Administrator logs off", scenarios["ScLogOff"].Text);
        Assert.True(scenarios.ContainsKey("ScGeneral"));
    }

    [Fact]
    public void Protection_profile_has_78_sfr_elements_with_their_first_paragraph()
    {
        var byId = Sfrs.Value.ToDictionary(r => r.Id);

        Assert.Equal(78, byId.Count);
        Assert.Equal("The TSF shall sound an audible alarm for a specified period of time upon detection of a potential security violation.",
            byId["FAU_ARP.1.1"].Text);
        Assert.StartsWith("The TSF shall record within each audit record at least the following information", byId["FAU_GEN.1.2"].Text);
    }

    [Fact]
    public void Sfr_text_skips_footnotes_running_headers_and_following_tables()
    {
        var byId = Sfrs.Value.ToDictionary(r => r.Id);

        // FAU_GEN.1.1's text starts after a page break with two footnotes, and is followed by a table.
        Assert.Equal(
            "The TSF shall be able to generate an audit record of the following auditable events: a) Start-up and shutdown of the audit " +
            "functions; b) All auditable events for the detailed level of audit as defined in Table 3; and c) [assignment: other auditable " +
            "events specific to the particular TIS system as defined by the ST writer].",
            byId["FAU_GEN.1.1"].Text);
        Assert.Equal("The TSF shall allow the Security Officer to specify alternative initial values to override the default values when " +
                     "an object or information is created.", byId["FMT_MSA.3.2"].Text);
        // Most elements start "The TSF shall"; a few start with their condition ("Upon detection of a data integrity
        // error, the TSF shall ..."). Every element says what the TSF shall do.
        Assert.All(byId.Values, r => Assert.Contains("TSF shall", r.Text));
    }

    [Fact]
    public void Sfr_words_stay_whole_where_the_font_changes_inside_them()
    {
        var byId = Sfrs.Value.ToDictionary(r => r.Id);

        // The Protection Profile sets assignments in italics, and often switches back to upright one letter early:
        // "t" italic, "o," upright. Words are built from letter positions, not font runs.
        Assert.Equal("The TSF shall ensure that any previous information content of a resource is made unavailable upon the " +
                     "[selection: allocation of the resource to, deallocation of the resource from] all objects.", byId["FDP_RIP.2.1"].Text);
        Assert.Equal("The TSF shall explicitly deny access of subjects to objects based on the [assignment: rules, based on security " +
                     "attributes, that explicitly deny access of subjects to objects as specified by ST writer].", byId["FDP_ACF.1.4"].Text);
        Assert.EndsWith("[assignment: list of identified entities].", byId["FPT_RPL.1.1"].Text, StringComparison.Ordinal);
        Assert.All(byId.Values, r => Assert.DoesNotMatch(@"\b[a-z]{2,} [a-z]\]", r.Text)); // "event s]", "origi n]"
    }

    [Fact]
    public void Sfr_text_ends_with_its_sentence_at_a_page_break_and_closes_up_dropped_footnote_marks()
    {
        var byId = Sfrs.Value.ToDictionary(r => r.Id);

        // FCS_CKM.1.1 ends at the foot of a page, after two footnote marks; the next page starts with a table.
        Assert.Equal("The TSF shall generate cryptographic keys in accordance with a specified cryptographic key generation algorithm " +
                     "[assignment: from list in table 5 and specified cryptographic key sizes [assignment: from table 6 that meet the " +
                     "following: FIPS 140-2 Level 3 and the X.509 Certificate Policy.", byId["FCS_CKM.1.1"].Text);
        Assert.All(byId.Values, r => Assert.DoesNotMatch(@" [.,;:\])]", r.Text));
        // A compound broken across lines is joined again.
        Assert.Contains("encryption-with-key-exchange-keys-for-symmetric-keys", byId["FCS_CKM.2.1"].Text, StringComparison.Ordinal);
    }
}
