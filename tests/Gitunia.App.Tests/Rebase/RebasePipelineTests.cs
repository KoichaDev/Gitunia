using Gitunia.Core.Keymap.Models;
using Gitunia.Core.Keymap;
using Gitunia.App.Tests.Fakes;
using Gitunia.Core.Overlays;
using Gitunia.Core.Rebase;
using Gitunia.Core.Status;
using Gitunia.Git.Operations;
using Gitunia.Git.Rebase;
using Gitunia.Git.Repositories;
using Gitunia.Git.Tests.Fixtures;
using Xunit;

namespace Gitunia.App.Tests.Rebase;

// The rebase actions end to end: command -> reducer -> effect -> runner -> handler -> real git -> dialog -> result.
[Trait("Os", "Independent")]
public class RebasePipelineTests
{
    [Fact]
    public async Task GivenADivergedBranch_WhenRebasingAfterConfirming_ThenItMovesOntoTheTargetAndNamesTheUndo()
    {
        using var repository = Diverged();
        var oldTip = repository.Head;
        var mainTip = repository.Git("rev-parse", "main").Trim();
        using var pipeline = await FeaturePipeline.OpenAsync(TestGit.Services, repository);

        pipeline.Dispatch(Onto(pipeline, mainTip));
        await pipeline.UntilAsync(() => pipeline.Confirm is not null);

        var prompt = pipeline.Confirm!.Prompt;
        Assert.Equal("Rebase", prompt.Title);
        Assert.Contains($"Rebase topic onto {mainTip[..7]}?", prompt.Lines, StringComparer.Ordinal);
        Assert.Equal(oldTip, repository.Head);
        Assert.False(pipeline.IsBusy);

        pipeline.Answer(ConfirmAnswer.Yes);
        Assert.True(pipeline.IsBusy);
        await pipeline.UntilAsync(() => !pipeline.IsBusy && pipeline.Statuses.Log.Latest is not null);

        Assert.Equal(mainTip, repository.Git("rev-parse", "HEAD~1").Trim());
        var latest = pipeline.Statuses.Log.Latest!;
        Assert.Equal(StatusSeverity.Info, latest.Severity);
        Assert.Contains($"was {oldTip[..7]}", latest.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GivenAMergeInTheReplayedRange_WhenAsking_ThenTheConfirmWarnsAndTheRebaseIsLinear()
    {
        using var repository = WithMergeOnTopic();
        using var pipeline = await FeaturePipeline.OpenAsync(TestGit.Services, repository);
        pipeline.Dispatch(Onto(pipeline, repository.Git("rev-parse", "main").Trim()));
        await pipeline.UntilAsync(() => pipeline.Confirm is not null);

        Assert.Contains(
            pipeline.Confirm!.Prompt.Lines,
            line => line.StartsWith("1 merge commit in that range will be flattened", StringComparison.Ordinal));
        pipeline.Answer(ConfirmAnswer.Yes);
        await pipeline.UntilAsync(() => !pipeline.IsBusy && pipeline.Statuses.Log.Latest is not null);

        Assert.Equal(string.Empty, repository.Git("rev-list", "--merges", "main..HEAD").Trim());
    }

    [Fact]
    public async Task GivenAConflictingBranch_WhenRebasing_ThenTheWarningPointsToContinueAndARebaseIsInProgress()
    {
        using var repository = TestRepositories.ConflictingBranches().Checkout("other");
        using var pipeline = await FeaturePipeline.OpenAsync(TestGit.Services, repository);
        pipeline.Dispatch(Onto(pipeline, repository.Git("rev-parse", "main").Trim()));
        await pipeline.UntilAsync(() => pipeline.Confirm is not null);

        pipeline.Answer(ConfirmAnswer.Yes);
        await pipeline.UntilAsync(() => !pipeline.IsBusy && pipeline.Statuses.Log.Latest is not null);

        var latest = pipeline.Statuses.Log.Latest!;
        Assert.Equal(StatusSeverity.Warning, latest.Severity);
        Assert.Contains("stopped on conflicts", latest.Text, StringComparison.Ordinal);
        Assert.Contains("continue", latest.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GivenACommit_WhenItsMessageIsRewrittenFromTheGraph_ThenSubjectAndBodyChange()
    {
        using var repository = Linear();
        using var pipeline = await FeaturePipeline.OpenAsync(QuickServices(), repository);

        pipeline.Dispatch(new QuickRebaseRequested(
            pipeline.TabId,
            QuickRebaseKind.Reword,
            repository.Git("rev-parse", "HEAD~1").Trim()));
        await pipeline.UntilAsync(() => pipeline.Host.State.Shell.RebaseEditor.IsEditingMessage);

        foreach (var key in new[] { "d" })
        {
            pipeline.Dispatch(new RebaseEditorKeyTyped(pipeline.TabId, new KeyEvent(key)));
        }

        pipeline.Dispatch(new RebaseEditorActionPressed(
            pipeline.TabId,
            ActionIds.RebaseEditorMessageSwitch,
            null,
            10));
        pipeline.Dispatch(new RebaseEditorKeyTyped(pipeline.TabId, new KeyEvent("B")));

        pipeline.Dispatch(new RebaseEditorActionPressed(
            pipeline.TabId,
            ActionIds.RebaseEditorMessageSave,
            null,
            10));
        await pipeline.UntilAsync(() => !pipeline.IsBusy && pipeline.Statuses.Log.Latest is not null);

        Assert.Equal(["One", "Two", "Threed", "Four"], Subjects(repository));
        Assert.Equal("Threed\n\nB", repository.Git("log", "-1", "--format=%B", "HEAD~1").Trim());
    }

    [Theory]
    [InlineData("HEAD", "Four")]
    [InlineData("HEAD~1", "Three")]
    public async Task GivenUncommittedChanges_WhenRewording_ThenTheMessageChangesAndTheChangesStay(
        string revision,
        string subject)
    {
        using var repository = Linear();
        var path = Path.Combine(repository.WorkingTreePath, "one.txt");
        File.WriteAllText(path, "changed\n");
        using var pipeline = await FeaturePipeline.OpenAsync(QuickServices(), repository);
        await pipeline.UntilAsync(() => pipeline.Host.Workspace.FindTab(pipeline.TabId)!.WorkingTree is not null);

        pipeline.Dispatch(new QuickRebaseRequested(
            pipeline.TabId,
            QuickRebaseKind.Reword,
            repository.Git("rev-parse", revision).Trim()));
        await pipeline.UntilAsync(() => pipeline.Host.State.Shell.RebaseEditor.IsEditingMessage);
        pipeline.Dispatch(new RebaseEditorKeyTyped(pipeline.TabId, new KeyEvent("!")));
        pipeline.Dispatch(new RebaseEditorActionPressed(
            pipeline.TabId,
            ActionIds.RebaseEditorMessageSave,
            null,
            10));
        await pipeline.UntilAsync(() => !pipeline.IsBusy && pipeline.Statuses.Log.Latest is not null);

        Assert.Contains($"{subject}!", Subjects(repository));
        Assert.Equal("changed\n", File.ReadAllText(path));
        Assert.Equal("M one.txt", repository.Git("status", "--porcelain").Trim());
    }

    [Fact]
    public async Task GivenStagedChanges_WhenRewordingTheTip_ThenTheyStayStaged()
    {
        using var repository = Linear();
        File.WriteAllText(Path.Combine(repository.WorkingTreePath, "one.txt"), "staged\n");
        repository.Git("add", "one.txt");
        using var pipeline = await FeaturePipeline.OpenAsync(QuickServices(), repository);
        await pipeline.UntilAsync(() => pipeline.Host.Workspace.FindTab(pipeline.TabId)!.WorkingTree is not null);
        var tree = repository.Git("rev-parse", "HEAD^{tree}");

        pipeline.Dispatch(new QuickRebaseRequested(pipeline.TabId, QuickRebaseKind.Reword, repository.Head));
        await pipeline.UntilAsync(() => pipeline.Host.State.Shell.RebaseEditor.IsEditingMessage);
        pipeline.Dispatch(new RebaseEditorKeyTyped(pipeline.TabId, new KeyEvent("!")));
        pipeline.Dispatch(new RebaseEditorActionPressed(
            pipeline.TabId,
            ActionIds.RebaseEditorMessageSave,
            null,
            10));
        await pipeline.UntilAsync(() => !pipeline.IsBusy && pipeline.Statuses.Log.Latest is not null);

        Assert.Equal("Four!", Subjects(repository)[^1]);
        Assert.Equal(tree, repository.Git("rev-parse", "HEAD^{tree}"));
        Assert.Equal("M  one.txt", repository.Git("status", "--porcelain").TrimEnd());
    }

    [Fact]
    public async Task GivenTheRootCommit_WhenFixingUp_ThenTheReasonIsShownAndNothingIsAsked()
    {
        using var repository = Linear();
        using var pipeline = await FeaturePipeline.OpenAsync(QuickServices(), repository);

        pipeline.Dispatch(new QuickRebaseRequested(
            pipeline.TabId,
            QuickRebaseKind.Fixup,
            repository.Git("rev-list", "--max-parents=0", "HEAD").Trim()));
        await pipeline.UntilAsync(() => !pipeline.IsBusy && pipeline.Statuses.Log.Latest is not null);

        Assert.Equal(StatusSeverity.Error, pipeline.Statuses.Log.Latest!.Severity);
        Assert.Contains("no commit before it", pipeline.Statuses.Log.Latest.Text, StringComparison.Ordinal);
        Assert.Null(pipeline.Confirm);
    }

    [Fact]
    public async Task GivenTrackedChanges_WhenDropping_ThenItIsRefusedBeforeAnyQuestion()
    {
        using var repository = Linear();
        File.WriteAllText(Path.Combine(repository.WorkingTreePath, "one.txt"), "changed\n");
        using var pipeline = await FeaturePipeline.OpenAsync(QuickServices(), repository);
        await pipeline.UntilAsync(() => pipeline.Host.Workspace.FindTab(pipeline.TabId)!.WorkingTree is not null);

        pipeline.Dispatch(new QuickRebaseRequested(pipeline.TabId, QuickRebaseKind.Drop, repository.Head));

        Assert.Contains("uncommitted changes", pipeline.Statuses.Log.Latest!.Text, StringComparison.Ordinal);
        Assert.Null(pipeline.Confirm);
        Assert.False(pipeline.IsBusy);
    }

    private static RebaseOntoRequested Onto(FeaturePipeline pipeline, string commit) =>
        new(pipeline.TabId, new RebaseSelection(null, null, commit));

    // The quick rebase writes its todo through a copy command instead of the app binary, which tests do not have.
    private static GitServices QuickServices()
    {
        var runner = IsolatedGit.CreateRunner();
        var detector = new RepositoryOperationDetector();
        var interactive = new InteractiveRebaseWriter(
            new OperationRunner(runner, detector),
            runner,
            detector,
            new SequenceEditorCommand(["cp"]),
            _ => null);

        return TestGit.Services with
        {
            InteractiveRebase = interactive,
            QuickRebase = new QuickRebaseWriter(runner, interactive),
        };
    }

    private static string[] Subjects(TestRepository repository) =>
        repository.Git("log", "--reverse", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static TestRepository Linear() =>
        TestRepository.Create()
            .Commit("One", new TestFile("one.txt", "1\n"))
            .Commit("Two", new TestFile("two.txt", "2\n"))
            .Commit("Three", new TestFile("three.txt", "3\n"))
            .Commit("Four", new TestFile("four.txt", "4\n"));

    private static TestRepository Diverged() =>
        TestRepository.Create()
            .Commit("Initial", new TestFile("base.txt", "base\n"))
            .CheckoutNewBranch("topic")
            .Commit("Topic change", new TestFile("topic.txt", "topic\n"))
            .Checkout("main")
            .Commit("Main change", new TestFile("main.txt", "main\n"))
            .Checkout("topic");

    private static TestRepository WithMergeOnTopic() =>
        TestRepository.Create()
            .Commit("Initial", new TestFile("base.txt", "base\n"))
            .CheckoutNewBranch("topic")
            .Commit("Topic change", new TestFile("topic.txt", "topic\n"))
            .CheckoutNewBranch("side")
            .Commit("Side change", new TestFile("side.txt", "side\n"))
            .Checkout("topic")
            .Commit("Topic again", new TestFile("topic2.txt", "topic2\n"))
            .Merge("side")
            .Checkout("main")
            .Commit("Main change", new TestFile("main.txt", "main\n"))
            .Checkout("topic");
}
