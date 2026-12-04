using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ServiceBusExplorer.App;
using ServiceBusExplorer.App.Views.Main;
using ServiceBusExplorer.ViewModels;
using Xunit;

namespace ServiceBusExplorer.UITests.Internal;

/// <summary>
/// Drives the real connect flow (MainWindowViewModel → AppBootstrapper) against the emulator
/// and walks the rendered navigation tree, the way a user would see it.
/// </summary>
public sealed class EmulatorNavigationTreeTests
{
    /// <summary>Runs only with <c>SBE_INTEGRATION=1</c> and the emulator from tests/Integration/emulator up.</summary>
#if SBE_INTEGRATION
    [AvaloniaFact]
#else
    [AvaloniaFact(Skip = "Build with SBE_INTEGRATION=1 and start the emulator (tests/Integration/emulator).")]
#endif
    [Trait("Category", "Emulator")]
    public async Task Connecting_to_emulator_renders_queues_topics_subscriptions_and_rules()
    {
        using var boot = new AppBootstrapper();
        var shell = new MainWindowViewModel(boot);
        var connect = Assert.IsType<ConnectViewModel>(shell.CurrentPage);

        connect.UseLocalEmulator();
        await connect.ConnectCommand.Execute();

        var main = await WaitForAsync(() => shell.CurrentPage as AppMainViewModel, () => connect.ErrorMessage);

        var window = new Window { Width = 1200, Height = 800, Content = new MainContentView { DataContext = main } };
        window.Show();

        await WaitForAsync(
            () => FindTopicNode(main)?.Children.OfType<SubscriptionNode>().FirstOrDefault(),
            () => connect.ErrorMessage);

        var tree = window.GetVisualDescendants().OfType<TreeView>().Single();
        for (var depth = 0; depth < 4; depth++)
        {
            foreach (var item in tree.GetLogicalDescendants().OfType<TreeViewItem>().ToList())
                item.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
        }

        var labels = tree.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

        var dump = "Rendered: " + string.Join(" | ", labels);
        Assert.True(labels.Contains("mvp.queue.active"), dump);
        Assert.True(labels.Contains("mvp.topic"), dump);
        Assert.True(labels.Contains("mvp.subscription") && labels.Contains("(0, 0)"), dump);
        Assert.True(labels.Contains("mvp.catch-all"), dump);

        var subscription = FindTopicNode(main)!.Children.OfType<SubscriptionNode>().First();
        main.Tree.SelectedNode = subscription;
        Assert.IsType<SubscriptionDetailViewModel>(main.Tree.CurrentContent);

        window.Close();
    }

    private static TopicNode? FindTopicNode(AppMainViewModel main) =>
        main.Tree.RootNodes.OfType<FolderNode>()
            .SelectMany(f => f.Children)
            .OfType<TopicNode>()
            .FirstOrDefault(t => t.Info.Name == "mvp.topic");

    private static async Task<T> WaitForAsync<T>(Func<T?> probe, Func<string?> error)
        where T : class
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            if (probe() is { } value)
                return value;
            if (error() is { Length: > 0 } message)
                Assert.Fail($"Connect failed: {message}");
            await Task.Delay(100);
        }

        Assert.Fail("Timed out waiting for the emulator-backed UI to load.");
        return null!;
    }
}

