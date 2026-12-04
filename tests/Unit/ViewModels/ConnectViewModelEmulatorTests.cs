#nullable enable
using System.Reactive.Linq;
using ServiceBusExplorer.ViewModels;
using Xunit;

namespace ServiceBusExplorer.UnitTests.ViewModels;

public sealed class ConnectViewModelEmulatorTests
{
    [Fact]
    public void UseLocalEmulator_FillsDefaultEmulatorString_AndNamespaceScope()
    {
        var vm = new ConnectViewModel { EntityPath = "orders" };

        vm.UseLocalEmulator();
        var request = vm.BuildConnectionRequest();

        Assert.Equal(ConnectViewModel.DefaultEmulatorConnectionString, vm.ConnectionString);
        Assert.Equal("localhost", request.NamespaceEndpoint);
        Assert.Equal(ConnectionScope.Namespace, request.Scope);
        Assert.Null(request.EntityPath);
        Assert.Equal(ConnectViewModel.DefaultEmulatorConnectionString, request.SasCredential!.Reveal());
    }

    [Theory]
    [InlineData("sb://localhost/", "localhost")]
    [InlineData("sb://127.0.0.1/", "127.0.0.1")]
    [InlineData("sb://host.docker.internal/", "host.docker.internal")]
    public void ApplyProfile_EmulatorProfileWithoutVault_PrefillsEmulatorString(string endpoint, string host)
    {
        var vm = new ConnectViewModel();

        vm.ApplyProfile(new ConnectionProfile("emulator", endpoint, ServiceBusAuthMode.Sas, null, null));

        Assert.Contains($"Endpoint=sb://{host};", vm.ConnectionString);
        Assert.Contains("UseDevelopmentEmulator=true", vm.ConnectionString);
        Assert.True(vm.ConnectCommand.CanExecute.FirstAsync().Wait());
    }

    [Fact]
    public void ApplyProfile_CloudProfileWithoutVault_ExplainsWhySasIsNeeded()
    {
        var vm = new ConnectViewModel();

        vm.ApplyProfile(new ConnectionProfile(
            "prod", "sb://example.servicebus.windows.net/", ServiceBusAuthMode.Sas, null, null));

        Assert.Equal(string.Empty, vm.ConnectionString);
        Assert.False(string.IsNullOrWhiteSpace(vm.StatusMessage));
    }

    [Fact]
    public void BuildConnectionRequest_WithEntityPath_UsesEntityScope()
    {
        var vm = new ConnectViewModel
        {
            ConnectionString = ConnectViewModel.DefaultEmulatorConnectionString,
            EntityPath = " mvp.topic ",
        };

        var request = vm.BuildConnectionRequest();

        Assert.Equal(ConnectionScope.Entity, request.Scope);
        Assert.Equal("mvp.topic", request.EntityPath);
    }
}
