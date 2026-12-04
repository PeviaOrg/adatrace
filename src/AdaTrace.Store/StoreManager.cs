using System.Security.Cryptography;
using Relate.Net;

namespace AdaTrace.Store;

/// <summary>
/// Keeps a project's store in step with its committed generated/ files. The store is committed too, so a clone can
/// query it at once: it records the hash of the inputs it was built from, and is rebuilt when they change, when it
/// is missing, or when it can't be opened on this machine. Only a folder that is a Relate store (it has a .relate
/// directory) is ever deleted.
/// </summary>
public static class StoreManager
{
    public const string InputsFile = "adatrace-inputs.sha256";
    private static readonly string[] Inputs = ["code.graph.json", "trace.json", "process.json", "summaries.json", "embeddings.json"];

    /// <summary>Whether the project's store exists and was built from its current generated/ files.</summary>
    public static bool IsCurrent(string project)
    {
        var marker = Path.Combine(project, "store", InputsFile);
        return File.Exists(marker) && File.ReadAllText(marker).Trim() == InputsHash(Path.Combine(project, "generated"));
    }

    /// <summary>Opens the store read-only, building it first if needed. Returns whether a build happened.</summary>
    public static (RelateDatabase Db, bool Built) OpenCurrent(string project, Action<string>? log = null)
    {
        var store = Path.Combine(project, "store");
        if (IsCurrent(project))
        {
            try
            {
                return (RelateDatabase.OpenReadOnly(store), false);
            }
            catch (RelateException e)
            {
                log?.Invoke($"store can't be opened here ({e.Message}); rebuilding {store}");
            }
        }
        else if (Directory.Exists(store))
        {
            log?.Invoke($"store is out of date; rebuilding {store}");
        }

        Build(project, store, log);
        return (RelateDatabase.OpenReadOnly(store), true);
    }

    private static void Build(string project, string store, Action<string>? log)
    {
        if (Directory.Exists(store))
        {
            if (!Directory.Exists(Path.Combine(store, ".relate")))
                throw new IOException($"{store} exists but is not a Relate store; not touching it");
            Directory.Delete(store, recursive: true);
        }
        var generated = Path.Combine(project, "generated");
        var hash = InputsHash(generated);
        var graph = GraphSet.Load(generated);
        using (var db = RelateDatabase.Open(store))
        {
            var result = StoreBuilder.Build(graph, db);
            log?.Invoke($"built {store}: {result.Nodes:N0} nodes, {result.Edges:N0} relationships in {result.Elapsed.TotalSeconds:F1}s");
        }
        File.WriteAllText(Path.Combine(store, InputsFile), hash + "\n");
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
