using AdaAstgen.Tests;
using AdaTrace.Store;
using Relate.Net;

namespace AdaTrace.Spec.Tests;

/// <summary>
/// The Relate store is committed (data/tokeneer/store/, directory mode) so a clone can query it at once. It must be
/// built from the committed generated/ files, open read-only on every OS CI runs, and be rebuilt rather than fail
/// when a machine can't open it. None of these tests write to the repo's own store.
/// </summary>
public sealed class CommittedStoreTests
{
    private static readonly string Project = Path.Combine(RepoPaths.Root, "data", "tokeneer");

    [Fact]
    public void The_committed_store_matches_the_committed_data_and_opens_read_only()
    {
        Assert.True(StoreManager.IsCurrent(Project),
            "data/tokeneer/store was built from other inputs: run any adatrace tool command to rebuild it, then commit it");

        var graph = GraphSet.Load(Path.Combine(Project, "generated"));
        using var db = RelateDatabase.OpenReadOnly(Path.Combine(Project, "store"));
        using var conn = db.Connect();

        Assert.Equal(graph.Nodes.Count, conn.Query("MATCH (n) RETURN count(n)").Scalar<long>());
        Assert.Equal(graph.Edges.Count, conn.Query("MATCH ()-[r]->() RETURN count(r)").Scalar<long>());
    }

    [Fact]
    public void A_store_that_cannot_be_opened_is_rebuilt_from_the_committed_data()
    {
        using var dir = new TempDirectory();
        var project = Path.Combine(dir.Path, "tokeneer");
        Copy(Path.Combine(Project, "generated"), Path.Combine(project, "generated"));
        Copy(Path.Combine(Project, "store"), Path.Combine(project, "store"));
        File.Delete(Path.Combine(project, "store", ".relate.lock")); // Relate can't open a store without it
        var log = new List<string>();

        var (db, built) = StoreManager.OpenCurrent(project, log.Add);
        using (db)
        using (var conn = db.Connect())
        {
            Assert.True(built);
            Assert.Contains(log, m => m.Contains("can't be opened here", StringComparison.Ordinal));
            Assert.True(conn.Query("MATCH (n) RETURN count(n)").Scalar<long>() > 0);
        }
        Assert.True(StoreManager.IsCurrent(project));
    }

    private static void Copy(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
