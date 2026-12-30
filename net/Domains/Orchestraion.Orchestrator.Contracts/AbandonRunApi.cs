using Orchestraion.MessageBus;

namespace Orchestraion.Orchestrator.Contracts;

[BusAddress("orchestrator")]
public static class AbandonRunApi
{
    public sealed record Command : RunCommand
    {
        public required Guid Id { get; init; }
    }
}
