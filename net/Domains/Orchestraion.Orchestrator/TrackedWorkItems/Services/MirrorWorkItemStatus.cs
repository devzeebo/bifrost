using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.WorkItems.Contracts;

namespace Orchestraion.TrackedWorkItems.Services;

public static class MirrorWorkItemStatusHandler
{
    public sealed record Message
    {
        public required Guid Id { get; init; }
        public required string Status { get; init; }
        public required string Actor { get; init; }
        public required string Reason { get; init; }
        public string? ExpectedStatus { get; init; }
        public string? RequestKey { get; init; }
    }

    public static async Task Handle(Message message, IOrchestraionBus bus)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(bus);

        try
        {
            await Change(message, message.ExpectedStatus, bus);
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.Validation)
        {
            if (!LooksLikeExpectedStateMismatch(ex.Error.Message))
            {
                throw new CommandValidationException(ex.Error.Message);
            }

            try
            {
                await Heal(message, bus, ex.Error.Message);
            }
            catch (BusException healEx) when (healEx.Error.Code == BusErrorCodes.Validation)
            {
                throw new CommandValidationException(healEx.Error.Message);
            }
        }
    }

    static async Task Heal(Message message, IOrchestraionBus bus, string originalDetail)
    {
        var ledger = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
            new GetWorkItemApi.Query { Id = message.Id }
        );

        var desired = TrackedWorkItemStatuses.Normalize(message.Status);
        var actual = TrackedWorkItemStatuses.Normalize(ledger.Status);

        if (string.Equals(actual, desired, StringComparison.Ordinal))
        {
            // Prior mirror committed; tracked append/commit did not — treat as success.
            return;
        }

        if (DefaultWorkItemLifecycle.Definition.IsTerminal(actual))
        {
            // Do not clobber succeeded/failed/canceled on the ledger.
            throw new CommandValidationException(originalDetail);
        }

        await Change(message, ledger.Status, bus);
    }

    static Task Change(Message message, string? expectedStatus, IOrchestraionBus bus) =>
        bus.Request<ChangeWorkItemStatusApi.Command, Unit>(
            new ChangeWorkItemStatusApi.Command
            {
                Id = message.Id,
                Status = message.Status,
                Actor = message.Actor,
                Reason = message.Reason,
                RequestKey = message.RequestKey,
                Expected = expectedStatus is null
                    ? null
                    : new JsonObject { ["status"] = expectedStatus },
            }
        );

    static bool LooksLikeExpectedStateMismatch(string detail) =>
        detail.Contains("no longer matches the expected state", StringComparison.Ordinal);
}
