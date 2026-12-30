using Orchestraion.Capabilities.Aggregate;
using Orchestraion.Capabilities.Events;
using Orchestraion.Capabilities.Projections;
using Marten;
using Wolverine.Marten;

namespace Orchestraion.Capabilities.Commands;

public static class CreateCapabilityHandler
{
    public static async Task Validate(CreateCapabilityApi.Command command, IQuerySession session)
    {
        if (string.IsNullOrWhiteSpace(command.Name))
        {
            throw new CommandValidationException("Name is required.");
        }

        if (string.IsNullOrWhiteSpace(command.Ask))
        {
            throw new CommandValidationException("Ask is required.");
        }

        if (await session.LoadAsync<CapabilityView.Model>(command.Id) is not null)
        {
            throw new CommandValidationException($"Capability {command.Id} already exists.");
        }

        await CapabilityNames.EnsureAvailable(session, command.Name.Trim());
    }

    [WolverinePost("/create-capability"), EmptyResponse]
    public static IStartStream Handle(CreateCapabilityApi.Command command)
    {
        var ask = command.Ask.Trim();
        var versionId = Guid.NewGuid();
        var snapshot = new CapabilityVersionSnapshot
        {
            Ask = ask,
            Criteria = [],
            Evals = [],
        };

        return MartenOps.StartStream<Capability>(
            command.Id,
            new CapabilityCreated
            {
                Id = command.Id,
                Name = command.Name.Trim(),
                Ask = ask,
            },
            new CapabilityVersionRecorded
            {
                VersionId = versionId,
                CapabilityId = command.Id,
                RecordedAt = DateTimeOffset.UtcNow,
                Snapshot = snapshot,
            }
        );
    }
}
