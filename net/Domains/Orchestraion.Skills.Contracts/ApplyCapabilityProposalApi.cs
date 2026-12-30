using Orchestraion.MessageBus;

namespace Orchestraion.Skills.Contracts;

[BusAddress("skills")]
public static class ApplyCapabilityProposalApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
        public required Guid ProposalId { get; init; }
    }

    public sealed record Response
    {
        /// <summary>Applied | Reoffered | Withdrawn</summary>
        public required string Outcome { get; init; }
        public string? Note { get; init; }
        public Proposal? Proposal { get; init; }
        public required IReadOnlyList<ChatMessage> Messages { get; init; }
        public required IReadOnlyList<Proposal> PendingProposals { get; init; }
    }
}
