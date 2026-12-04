using Microsoft.Extensions.Logging.Abstractions;
using ServiceBusExplorer.IntegrationTests.Fixtures;
using ServiceBusExplorer.Services;
using Xunit;

namespace ServiceBusExplorer.IntegrationTests.Scenarios;

/// <summary>
/// Exercises the same path the Avalonia app uses: a pasted emulator connection string goes
/// through <see cref="ConnectionContextFactory"/> and the resulting handles feed the services
/// that populate the navigation tree and run provisioning.
/// </summary>
public sealed class AppConnectionFlowEmulatorTests(ServiceBusEmulatorFixture fixture)
    : IClassFixture<ServiceBusEmulatorFixture>
{
    private const string SeededQueue = "mvp.queue.active";
    private const string SeededTopic = "mvp.topic";
    private const string SeededSubscription = "mvp.subscription";

    public static TheoryData<string> PastedConnectionStrings => new()
    {
        // Exactly what the emulator prints on startup.
        ServiceBusEmulatorFixture.MessagingConnectionString,
        // Admin-port variant from the Microsoft docs.
        ServiceBusEmulatorFixture.AdministrationConnectionString,
        // Explicit AMQP port.
        "Endpoint=sb://localhost:5672;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;",
        // Entity-scoped copy that still carries EntityPath.
        ServiceBusEmulatorFixture.MessagingConnectionString + "EntityPath=mvp.topic;",
    };

    [IntegrationTheory]
    [MemberData(nameof(PastedConnectionStrings))]
    public async Task Connect_with_pasted_emulator_string_browses_queues_topics_and_subscriptions(
        string connectionString)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await ConnectAsync(connectionString, ct);

        Assert.True(session.Context.Capabilities.CanBrowseEntities);

        var queues = await session.Namespace.BrowseQueuesAsync(session.BrowseRequest(BrowseSurface.Queues), ct);
        Assert.Null(queues.GuidanceMessage);
        Assert.Contains(queues.Items, q => q.Name == SeededQueue);

        var topics = await session.Namespace.BrowseTopicsAsync(session.BrowseRequest(BrowseSurface.Topics), ct);
        Assert.Null(topics.GuidanceMessage);
        Assert.Contains(topics.Items, t => t.Name == SeededTopic);

        var subscriptions = await session.Subscriptions.ListAsync(SeededTopic, ct);
        Assert.Contains(subscriptions, s => s.Name == SeededSubscription);

        var rules = await session.Subscriptions.ListRulesAsync(SeededTopic, SeededSubscription, ct);
        Assert.NotEmpty(rules);
    }

    [IntegrationFact]
    public async Task Provisioning_creates_and_deletes_queue_topic_subscription_and_rule()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await ConnectAsync(ServiceBusEmulatorFixture.MessagingConnectionString, ct);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var queueName = $"it.prov.q.{suffix}";
        var topicName = $"it.prov.t.{suffix}";
        const string subscriptionName = "it.prov.sub";
        const string ruleName = "it.prov.rule";

        var queue = await session.Queues.CreateAsync(new CreateQueueOptions(queueName), ct);
        Assert.Equal(EntityLifecycleKind.Succeeded, queue.Kind);

        var topic = await session.Topics.CreateAsync(new CreateTopicOptions(topicName), ct);
        Assert.Equal(EntityLifecycleKind.Succeeded, topic.Kind);

        try
        {
            var subscription = await session.Subscriptions.CreateAsync(
                new CreateSubscriptionOptions(topicName, subscriptionName), ct);
            Assert.Equal(EntityLifecycleKind.Succeeded, subscription.Kind);

            var rule = await session.Subscriptions.CreateRuleAsync(
                topicName,
                subscriptionName,
                new CreateSubscriptionRuleOptions(ruleName, RuleFilterKind.Sql, "color = 'red'"),
                ct);
            Assert.Equal(EntityLifecycleKind.Succeeded, rule.Kind);

            Assert.Contains(await session.Queues.ListAsync(ct), q => q.Name == queueName);
            Assert.Contains(await session.Topics.ListAsync(ct), t => t.Name == topicName);
            Assert.Contains(await session.Subscriptions.ListAsync(topicName, ct), s => s.Name == subscriptionName);
            Assert.Contains(
                await session.Subscriptions.ListRulesAsync(topicName, subscriptionName, ct),
                r => r.Name == ruleName);

            var deleteRule = await session.Subscriptions.DeleteRuleAsync(
                topicName, subscriptionName, ruleName, ct: ct);
            Assert.Equal(EntityLifecycleKind.Succeeded, deleteRule.Kind);

            var deleteSubscription = await session.Subscriptions.DeleteAsync(
                topicName, subscriptionName, ct: ct);
            Assert.Equal(EntityLifecycleKind.Succeeded, deleteSubscription.Kind);
        }
        finally
        {
            await session.Topics.DeleteAsync(topicName, ct: ct);
            await session.Queues.DeleteAsync(queueName, ct: ct);
        }

        Assert.DoesNotContain(await session.Queues.ListAsync(ct), q => q.Name == queueName);
        Assert.DoesNotContain(await session.Topics.ListAsync(ct), t => t.Name == topicName);
    }

    private async Task<AppSession> ConnectAsync(string connectionString, CancellationToken ct)
    {
        await fixture.WaitForHealthyAsync(ct);

        var factory = new ConnectionContextFactory(new UnusedVault());
        var request = new ConnectionRequest
        {
            NamespaceEndpoint = new Uri(
                connectionString.Split(';')[0]["Endpoint=".Length..]).Host,
            AuthMode = ServiceBusAuthMode.Sas,
            Scope = ConnectionScope.Namespace,
            SasCredential = new SensitiveCredential(connectionString),
        };

        var result = await factory.CreateAsync(request, ct);
        Assert.True(result.Success, $"{result.FailureCategory}: {result.FailureMessage}");

        var handles = Assert.IsType<ConnectionServiceHandles>(result.ServiceHandles);
        Assert.NotNull(handles.AdminClient);

        var adminAdapter = new ServiceBusAdminAdapter(handles.AdminClient!);
        var queues = new QueueService(adminAdapter, handles.Client, NullLogger<QueueService>.Instance);
        var topics = new TopicService(adminAdapter, NullLogger<TopicService>.Instance);
        var subscriptions = new SubscriptionService(
            new ServiceBusSubscriptionAdministrationAdapter(
                handles.AdminClient!,
                NullLogger<ServiceBusSubscriptionAdministrationAdapter>.Instance),
            NullLogger<SubscriptionService>.Instance);
        var ns = new NamespaceService(
            NullLogger<NamespaceService>.Instance,
            handles.AdminClient,
            queues,
            topics);

        return new AppSession(result.Context!, ns, queues, topics, subscriptions);
    }

    private sealed record AppSession(
        LiveConnectionContext Context,
        NamespaceService Namespace,
        QueueService Queues,
        TopicService Topics,
        SubscriptionService Subscriptions) : IAsyncDisposable
    {
        public NamespaceBrowseRequest BrowseRequest(BrowseSurface surface) =>
            new(Context.Scope, Context.EntityPath, Context.Capabilities, surface);

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private sealed class UnusedVault : ICredentialVault
    {
        public Task<CredentialVaultAvailabilityResult> GetAvailabilityAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CredentialVaultMutationResult> StoreAsync(
            CredentialReference reference, SensitiveCredential credential, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CredentialVaultRetrieveResult> RetrieveAsync(
            CredentialReference reference, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CredentialVaultMutationResult> DeleteAsync(
            CredentialReference reference, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
