using AdaAstgen.Tests;
using AdaTrace.Summaries;

namespace AdaTrace.Spec.Tests;

/// <summary>Tokeneer's summary inputs, built once from the committed code graph and sources.</summary>
public sealed class TokeneerSummaryInputs
{
    public static readonly string Data = Path.Combine(RepoPaths.Root, "data", "tokeneer");
    public IReadOnlyList<SummaryInput> Inputs { get; } =
        SummaryInputs.Build(Path.Combine(Data, "generated", "code.graph.json"), Path.Combine(Data, "code"));

    public SummaryInput Get(string id) => Inputs.Single(i => i.Id == id);
}

/// <summary>Summary prompts (docs/schema/summaries-v1.md): built only from the graph and the source, hashed for the cache.</summary>
public sealed class SummaryInputTests(TokeneerSummaryInputs tokeneer) : IClassFixture<TokeneerSummaryInputs>
{
    [Fact]
    public void Every_subprogram_and_package_gets_one_input_with_a_stable_hash()
    {
        Assert.Equal(617 + 63, tokeneer.Inputs.Count);
        Assert.Equal(tokeneer.Inputs.Count, tokeneer.Inputs.Select(i => i.Id).Distinct().Count());
        Assert.All(tokeneer.Inputs, i => Assert.Matches("^[0-9a-f]{64}$", i.InputHash));

        var again = new TokeneerSummaryInputs().Inputs;
        Assert.Equal(tokeneer.Inputs, again);
    }

    [Fact]
    public void Subprogram_prompt_carries_comment_contracts_neighbours_and_source()
    {
        var prompt = tokeneer.Get("sub:Door.UpdateDoorAlarm()").Prompt;

        Assert.StartsWith("Unit: procedure Door.UpdateDoorAlarm in door.adb\n", prompt, StringComparison.Ordinal);
        Assert.Contains("\nPost: ", prompt, StringComparison.Ordinal);
        Assert.Contains("\nCalled by: ", prompt, StringComparison.Ordinal);
        Assert.Contains("\nWrites package state: ", prompt, StringComparison.Ordinal);
        Assert.Contains("\nSource:\n", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("more lines not shown", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_units_are_cut_at_the_source_limit_and_say_so()
    {
        var longest = tokeneer.Inputs.Where(i => i.Id.StartsWith("sub:", StringComparison.Ordinal))
            .MaxBy(i => i.Prompt.Split('\n').Length)!;

        Assert.Contains("more lines not shown)", longest.Prompt, StringComparison.Ordinal);
        Assert.True(longest.Prompt.Split("\nSource:\n")[1].Split('\n').Length <= SummaryInputs.MaxSourceLines + 1);
    }

    [Fact]
    public void Package_prompt_lists_members_with_the_gist_of_their_comments()
    {
        var prompt = tokeneer.Get("pkg:Admin").Prompt;

        Assert.StartsWith("Unit: package Admin in admin.ads (body admin.adb)\n", prompt, StringComparison.Ordinal);
        Assert.Contains("- function AllowedOp: Returns true if Op is allowed for the current Admin", prompt, StringComparison.Ordinal);
        Assert.Contains("State and constants:\n", prompt, StringComparison.Ordinal);

        // Types-only packages have no members to list; their spec source is what tells the model what they are.
        var types = tokeneer.Get("pkg:AlarmTypes").Prompt;
        Assert.Contains("\nSpec source:\npackage AlarmTypes", types, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_system_prompt_is_part_of_the_hash()
    {
        var input = tokeneer.Get("pkg:Admin");
        Assert.Equal(input.InputHash, SummaryInputs.Hash(input.Prompt));
        Assert.NotEqual(input.InputHash, SummaryInputs.Hash(input.Prompt + " "));
    }

    [Fact]
    public void Committed_summaries_are_current()
    {
        // data/tokeneer/generated/summaries.json must hold a summary for every unit, made from today's input.
        var store = SummaryStore.Read(Path.Combine(TokeneerSummaryInputs.Data, "generated", "summaries.json"));
        var stale = tokeneer.Inputs.Where(i => !store.TryGetValue(i.Id, out var s) || s.InputHash != i.InputHash).Select(i => i.Id).ToList();

        Assert.True(stale.Count == 0,
            $"{stale.Count} missing or stale, e.g. {string.Join(", ", stale.Take(5))}. " +
            "Regenerate: OPENAI_API_KEY=... dotnet run --project src/AdaTrace.Cli -- summarize --project data/tokeneer");
        Assert.Equal(tokeneer.Inputs.Count, store.Count);
    }
}

/// <summary>The cache and the run, against a fake model: nothing here calls a real one.</summary>
public sealed class SummarizerTests
{
    private static readonly DateOnly Day = new(2026, 12, 2);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class FakeModel(string name = "fake-1") : ISummaryModel
    {
        public List<string> Prompts { get; } = [];
        public HashSet<string> FailOn { get; } = [];
        public string Name => name;

        public Task<ModelReply> SummarizeAsync(string prompt, CancellationToken cancellation)
        {
            lock (Prompts) Prompts.Add(prompt);
            if (FailOn.Contains(prompt)) throw new HttpRequestException("boom");
            return Task.FromResult(new ModelReply($"About {prompt}.", 10, 2));
        }
    }

    private static SummaryInput Input(string id, string prompt) => new(id, prompt, SummaryInputs.Hash(prompt));

    [Fact]
    public async Task First_run_summarizes_everything_and_a_rerun_sends_nothing()
    {
        using var dir = new TempDirectory();
        var store = Path.Combine(dir.Path, "summaries.json");
        SummaryInput[] inputs = [Input("sub:B", "b"), Input("sub:A", "a")];
        var model = new FakeModel();

        var first = await Summarizer.RunAsync(inputs, store, model, Day, cancellation: Ct);
        var bytes = File.ReadAllBytes(store);
        var second = await Summarizer.RunAsync(inputs, store, model, Day, cancellation: Ct);

        Assert.Equal((0, 2, 20L, 4L), (first.Reused, first.Generated, first.InputTokens, first.OutputTokens));
        Assert.Equal((2, 0), (second.Reused, second.Generated));
        Assert.Equal(2, model.Prompts.Count);
        Assert.Equal(bytes, File.ReadAllBytes(store));

        var a = SummaryStore.Read(store)["sub:A"];
        Assert.Equal(new Summary("sub:A", "About a.", "fake-1", "2026-12-02", inputs[1].InputHash), a);
    }

    [Fact]
    public async Task Changed_units_and_a_new_model_are_resent_and_vanished_units_dropped()
    {
        using var dir = new TempDirectory();
        var store = Path.Combine(dir.Path, "summaries.json");
        await Summarizer.RunAsync([Input("sub:A", "a"), Input("sub:B", "b"), Input("sub:C", "c")], store, new FakeModel(), Day, cancellation: Ct);

        var model = new FakeModel();
        var run = await Summarizer.RunAsync([Input("sub:A", "a"), Input("sub:B", "b changed")], store, model, Day, cancellation: Ct);
        Assert.Equal((1, 1, 1), (run.Reused, run.Generated, run.Removed));
        Assert.Equal(["b changed"], model.Prompts);
        Assert.Equal(["sub:A", "sub:B"], SummaryStore.Read(store).Keys.Order(StringComparer.Ordinal));

        var other = new FakeModel("fake-2");
        await Summarizer.RunAsync([Input("sub:A", "a"), Input("sub:B", "b changed")], store, other, Day, cancellation: Ct);
        Assert.Equal(2, other.Prompts.Count);
        Assert.All(SummaryStore.Read(store).Values, s => Assert.Equal("fake-2", s.Model));
    }

    [Fact]
    public async Task Failures_are_reported_and_the_rest_is_saved()
    {
        using var dir = new TempDirectory();
        var store = Path.Combine(dir.Path, "summaries.json");
        var model = new FakeModel();
        model.FailOn.Add("b");

        var run = await Summarizer.RunAsync([Input("sub:A", "a"), Input("sub:B", "b")], store, model, Day, cancellation: Ct);

        Assert.Equal(["sub:B"], run.Failed);
        Assert.Equal(["sub:A"], SummaryStore.Read(store).Keys);
    }

    [Fact]
    public async Task Limit_caps_how_many_units_one_run_sends()
    {
        using var dir = new TempDirectory();
        var store = Path.Combine(dir.Path, "summaries.json");
        var model = new FakeModel();

        var run = await Summarizer.RunAsync([Input("sub:A", "a"), Input("sub:B", "b"), Input("sub:C", "c")], store, model, Day, limit: 2, cancellation: Ct);

        Assert.Equal(2, run.Generated);
        Assert.Equal(2, SummaryStore.Read(store).Count);
    }

    [Fact]
    public void Store_escapes_text_and_round_trips()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "summaries.json");
        var summary = new Summary("sub:X", "Quotes \" and\nnewlines, é.", "m", "2026-12-02", new string('0', 64));

        File.WriteAllBytes(path, SummaryStore.Write([summary]));

        Assert.Equal(summary, SummaryStore.Read(path)["sub:X"]);
        Assert.Empty(SummaryStore.Read(Path.Combine(dir.Path, "absent.json")));
    }
}
