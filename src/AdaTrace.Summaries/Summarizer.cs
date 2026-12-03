namespace AdaTrace.Summaries;

/// <summary>Outcome of a run: how many summaries were reused, generated or failed, and the tokens spent.</summary>
public sealed record SummaryRun(int Reused, int Generated, IReadOnlyList<string> Failed, long InputTokens, long OutputTokens, int Removed);

/// <summary>
/// Brings summaries.json up to date: a unit keeps its summary while its input hash and the model are unchanged;
/// new or changed units go to the model; units no longer in the graph are dropped. Progress is saved every
/// <see cref="SaveEvery"/> results, so an interrupted run resumes where it stopped.
/// </summary>
public static class Summarizer
{
    public const int SaveEvery = 25;

    /// <summary>The units whose committed summary is missing, stale or from another model.</summary>
    public static IReadOnlyList<SummaryInput> Pending(IReadOnlyList<SummaryInput> inputs, IReadOnlyDictionary<string, Summary> cached, string model) =>
        inputs.Where(i => !cached.TryGetValue(i.Id, out var s) || s.InputHash != i.InputHash || s.Model != model).ToList();

    public static async Task<SummaryRun> RunAsync(
        IReadOnlyList<SummaryInput> inputs, string storePath, ISummaryModel model, DateOnly today,
        int parallelism = 8, int? limit = null, Action<string>? log = null, CancellationToken cancellation = default)
    {
        var cached = SummaryStore.Read(storePath);
        var ids = inputs.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var pending = Pending(inputs, cached, model.Name);
        var todo = limit is { } n ? pending.Take(n).ToList() : pending;

        var results = cached.Values.Where(s => ids.Contains(s.Id)).ToDictionary(s => s.Id, StringComparer.Ordinal);
        var removed = cached.Count - results.Count;
        var failed = new List<string>();
        var gate = new object();
        long inTokens = 0, outTokens = 0;
        var done = 0;
        var date = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        await Parallel.ForEachAsync(todo, new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellation },
            async (input, ct) =>
            {
                try
                {
                    var reply = await model.SummarizeAsync(input.Prompt, ct);
                    lock (gate)
                    {
                        results[input.Id] = new Summary(input.Id, reply.Summary, model.Name, date, input.InputHash);
                        inTokens += reply.InputTokens;
                        outTokens += reply.OutputTokens;
                        if (++done % SaveEvery == 0)
                        {
                            File.WriteAllBytes(storePath, SummaryStore.Write(results.Values));
                            log?.Invoke($"{done}/{todo.Count} summarized");
                        }
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    lock (gate)
                    {
                        failed.Add(input.Id);
                        log?.Invoke($"failed {input.Id}: {e.Message}");
                    }
                }
            });

        File.WriteAllBytes(storePath, SummaryStore.Write(results.Values));
        failed.Sort(StringComparer.Ordinal);
        return new SummaryRun(inputs.Count - pending.Count, done, failed, inTokens, outTokens, removed);
    }
}
