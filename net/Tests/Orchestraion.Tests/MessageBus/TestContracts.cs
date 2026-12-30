using Orchestraion.MessageBus;

namespace Orchestraion.Tests.MessageBus;

[BusAddress("echo")]
public static class EchoApi
{
    public sealed record Command
    {
        public required string Payload { get; init; }
    }

    public sealed record Response
    {
        public required string Value { get; init; }
    }
}

public sealed record StatusChangedEvent
{
    public required string Status { get; init; }
}
