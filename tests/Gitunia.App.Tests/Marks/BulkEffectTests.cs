using Gitunia.App.Branches;
using Gitunia.App.Stash;
using Gitunia.App.Tests.Tags;
using Gitunia.App.Worktrees;
using Gitunia.Core.Branches;
using Gitunia.Core.Marks;
using Gitunia.Core.Stash;
using Gitunia.Core.Status;
using Gitunia.Core.Workspaces.Tabs;
using Gitunia.Core.Worktrees;
using Gitunia.Git.Repositories.Models;
using Gitunia.Git.Tests.Fixtures;
using Xunit;

namespace Gitunia.App.Tests.Marks;

// Real git on temporary repositories: the actions on several marked rows.
[Trait("Os", "Independent")]
public class BulkEffectTests
{
    private static readonly TabId Tab = new(1);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GivenAMergedAndAnUnmergedBranch_WhenDeleting_ThenTheMergedGoesAndTheOtherIsAskedAbout()
    {
        using var repository = TestRepositories.Linear();
        repository.Git("branch", "merged");
        repository.Git("switch", "-qc", "unmerged");
        repository.WriteFile("new.txt", "x\n");
        repository.Git("add", "new.txt");
        repository.Git("commit", "-qm", "only here");
        var unmergedHash = repository.Head;
        repository.Git("switch", "-q", "main");
        var location = await LocateAsync(repository);
        var effect = new DeleteBranchesEffect(
            Tab,
            location,
            [new BranchDeletion("merged", repository.Head, null), new BranchDeletion("unmerged", unmergedHash, null)],
            false,
            null);

        var finished = await RunAsync(effect);

        Assert.Equal("Deleted 1 branch", finished.Text);
        Assert.Equal($"Restore: git branch merged {repository.Head}", finished.Detail);
        var force = Assert.IsType<BranchesNeedForce>(finished.Then);
        Assert.Equal("unmerged", Assert.Single(force.Branches).Name);
        Assert.Equal(["main", "unmerged"], Branches(repository));
    }

    [Fact]
    public async Task GivenOneBranchThatIsGone_WhenForceDeleting_ThenTheOthersStillGo()
    {
        using var repository = TestRepositories.Linear();
        repository.Git("branch", "left");
        var location = await LocateAsync(repository);
        var effect = new DeleteBranchesEffect(
            Tab,
            location,
            [new BranchDeletion("gone", repository.Head, null), new BranchDeletion("left", repository.Head, null)],
            true,
            null);

        var finished = await RunAsync(effect);

        Assert.StartsWith("Deleted 1 branch, 1 failed: gone: ", finished.Text, StringComparison.Ordinal);
        Assert.Equal(StatusSeverity.Error, finished.Severity);
        Assert.Equal(["main"], Branches(repository));
    }

    [Fact]
    public async Task GivenThreeStashes_WhenDroppingTheNewestAndTheOldest_ThenTheMiddleOneStays()
    {
        using var repository = TestRepositories.Linear();
        foreach (var message in (string[])["first", "second", "third"])
        {
            repository.WriteFile("file.txt", $"{message}\n");
            repository.Git("stash", "push", "-qm", message);
        }

        var location = await LocateAsync(repository);
        var stashes = (await TestGit.Services.Stashes.ReadStashesAsync(location, Token)).Items;
        var dispatcher = new RecordingDispatcher();

        new StashEffectHandler(TestGit.Services.StashWriter, dispatcher, new ShutdownTasks())
            .Handle(new DropStashesEffect(Tab, location, [stashes[0], stashes[2]]), Token);

        var finished = Assert.IsType<BulkFinished>(await dispatcher.NextAsync(Token));
        Assert.Equal("Dropped 2 stashes", finished.Text);
        var left = repository.Git("stash", "list");
        Assert.Contains("second", left, StringComparison.Ordinal);
        Assert.DoesNotContain("first", left, StringComparison.Ordinal);
        Assert.DoesNotContain("third", left, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GivenACleanAndADirtyWorktree_WhenRemoving_ThenTheCleanGoesAndTheDirtyIsAskedAbout()
    {
        using var repository = TestRepositories.Linear();
        var clean = Path.GetFullPath(Path.Combine(repository.WorkingTreePath, "..", "clean-tree"));
        var dirty = Path.GetFullPath(Path.Combine(repository.WorkingTreePath, "..", "dirty-tree"));
        repository.Git("worktree", "add", "-q", "-b", "clean", clean);
        repository.Git("worktree", "add", "-q", "-b", "dirty", dirty);
        await File.WriteAllTextAsync(Path.Combine(dirty, "new.txt"), "x", Token);
        var location = await LocateAsync(repository);
        var dispatcher = new RecordingDispatcher();

        new WorktreeEffectHandler(TestGit.Services.Worktrees, TestGit.Services.Discovery, dispatcher)
            .Handle(new RemoveWorktreesEffect(Tab, location, [clean, dirty], false), Token);

        var finished = Assert.IsType<BulkFinished>(await dispatcher.NextAsync(Token));
        Assert.Equal("Removed 1 worktree", finished.Text);
        Assert.Equal([dirty], Assert.IsType<WorktreesNeedForce>(finished.Then).Paths);
        Assert.False(Directory.Exists(clean));
        Assert.True(Directory.Exists(dirty));
    }

    private static async Task<BulkFinished> RunAsync(BranchEffect effect)
    {
        var dispatcher = new RecordingDispatcher();
        new BranchEffectHandler(TestGit.Services.Branches, dispatcher, new ShutdownTasks()).Handle(effect, Token);

        return Assert.IsType<BulkFinished>(await dispatcher.NextAsync(Token));
    }

    private static string[] Branches(TestRepository repository) =>
        repository.Git("branch", "--format=%(refname:short)").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static async Task<RepositoryLocation> LocateAsync(TestRepository repository) =>
        await TestGit.Services.Discovery.DiscoverAsync(repository.WorkingTreePath, Token);
}
