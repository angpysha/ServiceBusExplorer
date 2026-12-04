using System.Reactive;
using ReactiveUI;
using ServiceBusExplorer.ViewModels;

namespace ServiceBusExplorer.App;

public class AppMainViewModel : ReactiveObject
{
    public string NamespaceName { get; }
    public DashboardViewModel Dashboard { get; }
    public NavTreeViewModel Tree { get; }

    public ReactiveObject? CurrentContent => Tree.CurrentContent;

    /// Set by MainWindowViewModel after construction so it can navigate back to ConnectView.
    public ReactiveCommand<Unit, Unit>? DisconnectCommand { get; set; }

    public AppMainViewModel(
        MainViewModel mainVm,
        ISubscriptionService? subscriptions = null,
        IMessageBrowseService? browse = null,
        IMessageSendService? send = null,
        IMessageReceiveService? receive = null,
        IPurgeService? purge = null,
        IConfirmationService? confirmation = null)
    {
        NamespaceName = mainVm.NamespaceName ?? "Service Bus Explorer";
        Dashboard = mainVm.Dashboard;

        Func<string, string, SubscriptionDetailViewModel>? detailFactory = null;
        if (subscriptions is not null && browse is not null && send is not null &&
            receive is not null && purge is not null && confirmation is not null)
        {
            detailFactory = (topic, subscription) => new SubscriptionDetailViewModel(
                subscriptions, browse, send, receive, purge, confirmation, topic, subscription);
        }

        Tree = new NavTreeViewModel(mainVm, subscriptions, detailFactory);

        Tree.WhenAnyValue(x => x.CurrentContent)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(CurrentContent)));
    }
}
