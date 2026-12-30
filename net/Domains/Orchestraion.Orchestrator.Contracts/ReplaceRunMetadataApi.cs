using System.Text.Json.Nodes;
using Orchestraion.MessageBus;

namespace Orchestraion.Orchestrator.Contracts;

[BusAddress("orchestrator")]
public static class ReplaceRunMetadataApi
{
    public sealed record Command : RunCommand
    {
        public required Guid Id { get; init; }
        public required JsonObject Metadata { get; init; }
    }
}
