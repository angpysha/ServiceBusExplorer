using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ServiceBusExplorer.ViewModels;

namespace ServiceBusExplorer.App.Views.Connect;

public partial class ConnectView : UserControl
{
    public ConnectView() => InitializeComponent();

    private async void OnConnectToEmulator(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ConnectViewModel vm)
            return;

        vm.UseLocalEmulator();
        if (await vm.ConnectCommand.CanExecute.FirstAsync())
            await vm.ConnectCommand.Execute();
    }

    // Restore only non-secret metadata; SAS must always be entered again unless vault retrieve succeeds.
    private async void OnHistorySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0 && e.AddedItems[0] is ConnectionProfile profile
            && DataContext is ConnectViewModel vm)
        {
            await vm.ApplyProfileAsync(profile);
            ConnectionStringBox.Focus();
        }
    }
}
