using System.Text.RegularExpressions;

namespace AdaTrace.Spec.Documents;

/// <summary>A requirement as a document states it: id, text, and for SRS conditions the group it's listed under.</summary>
public sealed record RequirementText(string Id, string Text, string? Category = null);

public sealed record SrsResult(IReadOnlyList<RequirementText> Scenarios, IReadOnlyList<RequirementText> Conditions, IReadOnlyList<string> Duplicates);

/// <summary>
/// Tokeneer's System Requirements Specification (41_1): scenarios ("5.2.1 User gains allowed initial access to
/// Enclave") and their conditions, each an id line (<c>ScGainInitial.Ass.ValidStart</c>) followed by its text up to
/// the next id, group heading or section heading. The id's middle part names the group (Ass, Suc, Fail, Con).
/// A scenario's id is its conditions' common prefix; its text is its heading.
/// </summary>
public static partial class SrsReader
{
    private static readonly Dictionary<string, string> Categories = new(StringComparer.Ordinal)
    {
        ["Ass"] = "Assumptions",
        ["Suc"] = "Success End-conditions",
        ["Fail"] = "Failure Conditions",
        ["Con"] = "Constraints",
    };

    private static readonly HashSet<string> GroupHeadings = new(StringComparer.Ordinal)
    {
        "Description", "Stimulus", "Assumptions", "Success End-conditions", "Failure Conditions", "Constraints", "Rationale",
    };

    public static SrsResult Read(string pdfPath)
    {
        var lines = PdfText.Lines(pdfPath);
        var conditions = new List<RequirementText>();
        var duplicates = new List<string>();
        var scenarioTitles = new Dictionary<string, string>(StringComparer.Ordinal);
        string? heading = null;

        for (var i = 0; i < lines.Count; i++)
        {
            var text = lines[i].Text.Trim();
            if (SectionHeading().Match(text) is { Success: true } section)
            {
                heading = section.Groups[1].Value.Trim();
                continue;
            }
            if (ConditionId().Match(text) is not { Success: true } id) continue;

            var body = new List<string>();
            for (var j = i + 1; j < lines.Count && !EndsCondition(lines[j].Text.Trim()); j++) body.Add(lines[j].Text.Trim());

            var conditionId = id.Value;
            if (conditions.Any(c => c.Id == conditionId))
            {
                duplicates.Add(conditionId);
                continue;
            }
            var category = Categories.GetValueOrDefault(id.Groups[2].Value, id.Groups[2].Value);
            conditions.Add(new RequirementText(conditionId, Join(body), category));
            if (heading is not null) scenarioTitles.TryAdd(id.Groups[1].Value, heading);
        }

        var scenarios = conditions.Select(c => ScenarioOf(c.Id)).Distinct()
            .Select(s => new RequirementText(s, scenarioTitles.GetValueOrDefault(s, s)))
            .ToList();
        return new SrsResult(scenarios, conditions, duplicates);
    }

    public static string ScenarioOf(string conditionId) => conditionId[..conditionId.IndexOf('.')];

    private static bool EndsCondition(string line) =>
        ConditionId().IsMatch(line) || GroupHeadings.Contains(line) || SectionHeading().IsMatch(line);

    /// <summary>
    /// Lines of one text joined with single spaces; bullet glyphs, which don't survive PDF extraction, dropped; no
    /// space before closing punctuation (left where a dropped superscript footnote mark sat, as in "Policy 13."), and
    /// none after a line that ends in a hyphen, where a compound was broken ("key-exchange-keys-" / "for-symmetric-keys").
    /// </summary>
    internal static string Join(IEnumerable<string> lines) =>
        HyphenBreak().Replace(SpaceBeforeClosing().Replace(
            string.Join(' ', string.Join(' ', lines).Replace('�', ' ').Replace('•', ' ').Replace('', ' ')
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
            "$1"), "$1-");

    [GeneratedRegex(@" ([.,;:\])])")]
    private static partial Regex SpaceBeforeClosing();

    [GeneratedRegex(@"(\p{L})- (?=\p{L})")]
    private static partial Regex HyphenBreak();

    [GeneratedRegex(@"^(Sc[A-Za-z]+)\.([A-Za-z]+)\.[A-Za-z0-9_]+$")]
    private static partial Regex ConditionId();

    [GeneratedRegex(@"^\d+(?:\.\d+)+\.?\s+(\S.*)$")]
    private static partial Regex SectionHeading();
}

/// <summary>
/// Tokeneer's Protection Profile (31_2): security functional requirement elements, each an id line
/// (<c>FAU_GEN.1.2</c>) followed by one paragraph, "The TSF shall ...". The paragraph ends at a paragraph break,
/// "Application Notes", the next id or a heading, or at a page break after a full stop; tables that follow an
/// element are not part of it.
/// </summary>
public static partial class ProtectionProfileReader
{
    public static IReadOnlyList<RequirementText> Read(string pdfPath)
    {
        var lines = PdfText.Lines(pdfPath);
        var result = new List<RequirementText>();
        for (var i = 0; i < lines.Count; i++)
        {
            var id = lines[i].Text.Trim();
            if (!ElementId().IsMatch(id) || result.Any(r => r.Id == id)) continue;

            var body = new List<string>();
            for (var j = i + 1; j < lines.Count; j++)
            {
                var text = lines[j].Text.Trim();
                if (ElementId().IsMatch(text) || text.StartsWith("Application Notes", StringComparison.Ordinal) || Heading().IsMatch(text)) break;
                if (body.Count > 0 && lines[j].StartsParagraph && lines[j].Page == lines[j - 1].Page) break;
                // An element is one sentence: if it ended at the foot of the page, what the next page starts with
                // (FCS_CKM.1.1: a table of algorithms) is not part of it.
                if (body.Count > 0 && lines[j].Page != lines[j - 1].Page && body[^1].EndsWith('.')) break;
                body.Add(text);
            }
            result.Add(new RequirementText(id, SrsReader.Join(body)));
        }
        return result;
    }

    [GeneratedRegex(@"^F[A-Z]{2}_[A-Z]{3}\.\d+\.\d+$")]
    private static partial Regex ElementId();

    [GeneratedRegex(@"^\d+(?:\.\d+)+\.?\s+\S")]
    private static partial Regex Heading();
}
