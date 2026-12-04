#nullable enable
using System.Diagnostics.CodeAnalysis;
using Azure;
using Azure.Core;
using ServiceBusExplorer.Services;
using Xunit;

namespace ServiceBusExplorer.ContractTests.Administration;

/// <summary>
/// The Service Bus emulator returns unquoted ETags, which <c>ResponseHeaders.ETag</c> rejects.
/// Subscription/rule create must still succeed and keep the raw value as the version.
/// </summary>
public sealed class EmulatorETagTests
{
    [Theory]
    [InlineData("638691234567890000", "638691234567890000")]
    [InlineData("\"0x8DD\"", "\"0x8DD\"")]
    [InlineData("W/\"weak\"", "W/\"weak\"")]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    public void ExtractVersion_ReadsRawHeader_WithoutParsing(string? header, string? expected)
    {
        var response = Response.FromValue(1, new HeaderResponse(header));

        Assert.Equal(expected, ServiceBusSubscriptionAdministrationAdapter.ExtractVersion(response));
    }

    private sealed class HeaderResponse(string? etag) : Response
    {
        public override int Status => 200;
        public override string ReasonPhrase => "OK";
        public override Stream? ContentStream { get; set; }
        public override string ClientRequestId { get; set; } = string.Empty;
        public override void Dispose() { }

        protected override bool ContainsHeader(string name) =>
            etag is not null && name.Equals("ETag", StringComparison.OrdinalIgnoreCase);

        protected override IEnumerable<HttpHeader> EnumerateHeaders() =>
            etag is null ? [] : [new HttpHeader("ETag", etag)];

        protected override bool TryGetHeader(string name, [NotNullWhen(true)] out string? value)
        {
            value = ContainsHeader(name) ? etag : null;
            return value is not null;
        }

        protected override bool TryGetHeaderValues(string name, [NotNullWhen(true)] out IEnumerable<string>? values)
        {
            values = ContainsHeader(name) ? [etag!] : null;
            return values is not null;
        }
    }
}
