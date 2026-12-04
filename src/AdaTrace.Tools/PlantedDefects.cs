using System.Text.Json;
using AdaTrace.Generate;

namespace AdaTrace.Tools;

/// <summary>
/// The defects planted in a project's synthetic process data, read from the <c>planted</c> array of process.json
/// (docs/schema/process-v1.md). The demo checks the tools' answers against them.
/// </summary>
public static class PlantedDefects
{
    public static IReadOnlyList<PlantedDefect> Read(string processJson)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(processJson));
        if (!json.RootElement.TryGetProperty("planted", out var planted))
            throw new InvalidDataException($"{processJson} has no planted array");
        return planted.EnumerateArray().Select(d => new PlantedDefect(
                d.GetProperty("kind").GetString()!,
                d.GetProperty("summary").GetString()!,
                d.GetProperty("expected").EnumerateObject().ToDictionary(
                    x => x.Name, x => (IReadOnlyList<string>)x.Value.EnumerateArray().Select(v => v.GetString()!).ToList())))
            .ToList();
    }
}
