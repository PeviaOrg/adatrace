using AdaAstgen.Tests;
using AdaTrace.Store;
using Relate.Net;

namespace AdaTrace.Spec.Tests;

/// <summary>
/// The Relate store is committed (data/tokeneer/store.cl, single-file mode, with the hash of its inputs in
/// store.cl.sha256) so a clone can query it at once. It must be built from the committed generated/ files, open
/// read-only on every OS CI runs, and be rebuilt rather than fail when a machine can't open it. None of these tests
/// write to the repo's own store.
/// </summary>
public sealed class CommittedStoreTests
{
    private static readonly string Project = Path.Combine(RepoPaths.Root, "data", "tokeneer");

    [Fact]
    public void The_committed_store_matches_the_committed_data_and_opens_read_only()
    {
        Assert.True(StoreManager.IsCurrent(Project),
            "data/tokeneer/store.cl was built from other inputs: run any adatrace tool command to rebuild it, then commit it");

        var graph = GraphSet.Load(Path.Combine(Project, "generated"));
        using var db = RelateDatabase.OpenReadOnly(StoreManager.StorePath(Project));
        using var conn = db.Connect();

        Assert.Equal(graph.Nodes.Count, conn.Query("MATCH (n) RETURN count(n)").Scalar<long>());
        Assert.Equal(graph.Edges.Count, conn.Query("MATCH ()-[r]->() RETURN count(r)").Scalar<long>());
    }

    [Fact]
    public void The_committed_store_is_one_file_and_its_sidecar()
    {
        Assert.True(File.Exists(Path.Combine(Project, "store.cl")));
        Assert.True(File.Exists(Path.Combine(Project, "store.cl.sha256")));
        Assert.False(Directory.Exists(Path.Combine(Project, "store")), "the directory-mode store is gone; data/tokeneer/store/ must not exist");
    }

    [Fact]
    public void A_built_store_is_exactly_one_file_and_its_sidecar()
    {
        using var dir = new TempDirectory();
        var project = Path.Combine(dir.Path, "tokeneer");
        Copy(Path.Combine(Project, "generated"), Path.Combine(project, "generated"));

        var (db, built) = StoreManager.OpenCurrent(project);
        db.Dispose();

        Assert.True(built);
        Assert.Equal(["generated", "store.cl", "store.cl.sha256"],
            Directory.EnumerateFileSystemEntries(project).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
        Assert.True(StoreManager.IsCurrent(project));
    }

    [Fact]
    public void A_store_that_cannot_be_opened_is_rebuilt_from_the_committed_data()
    {
        using var dir = new TempDirectory();
        var project = Path.Combine(dir.Path, "tokeneer");
        Copy(Path.Combine(Project, "generated"), Path.Combine(project, "generated"));
        File.Copy(Path.Combine(Project, "store.cl.sha256"), Path.Combine(project, "store.cl.sha256"));
        File.WriteAllText(Path.Combine(project, "store.cl"), "not a Relate store"); // current by its hash, but unreadable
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
