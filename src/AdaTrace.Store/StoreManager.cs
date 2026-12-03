using System.Security.Cryptography;
using Relate.Net;

namespace AdaTrace.Store;

/// <summary>
/// Keeps a project's store in step with its committed generated/ files: the store records the hash of the inputs it
/// was built from, and is rebuilt when they change or it is missing. Only a folder that is a Relate store (it has a
/// .relate directory) is ever deleted.
/// </summary>
public static class StoreManager
{
    private const string InputsFile = "adatrace-inputs.sha256";
    private static readonly string[] Inputs = ["code.graph.json", "trace.json", "process.json", "summaries.json", "embeddings.json"];

    /// <summary>Builds the store if needed and opens it read-only. Returns whether a build happened.</summary>
    public static (RelateDatabase Db, bool Built) OpenCurrent(string project, Action<string>? log = null)
    {
        var generated = Path.Combine(project, "generated");
        var store = Path.Combine(project, "store");
        var hash = InputsHash(generated);
        var marker = Path.Combine(store, InputsFile);

        var current = File.Exists(marker) && File.ReadAllText(marker).Trim() == hash;
        if (!current)
        {
            if (Directory.Exists(store))
            {
                if (!Directory.Exists(Path.Combine(store, ".relate")))
                    throw new IOException($"{store} exists but is not a Relate store; not touching it");
                log?.Invoke($"store is out of date; rebuilding {store}");
                Directory.Delete(store, recursive: true);
            }
            var graph = GraphSet.Load(generated);
            using (var db = RelateDatabase.Open(store))
            {
                var result = StoreBuilder.Build(graph, db);
                log?.Invoke($"built {store}: {result.Nodes:N0} nodes, {result.Edges:N0} relationships in {result.Elapsed.TotalSeconds:F1}s");
            }
            File.WriteAllText(marker, hash + "\n");
        }
        return (RelateDatabase.OpenReadOnly(store), !current);
    }

    private static string InputsHash(string generated)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in Inputs)
        {
            var path = Path.Combine(generated, file);
            if (!File.Exists(path)) throw new FileNotFoundException($"{path} not found", path);
            sha.AppendData(System.Text.Encoding.UTF8.GetBytes(file + "\n"));
            sha.AppendData(File.ReadAllBytes(path));
        }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
