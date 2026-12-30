using Orchestraion.Capabilities.Aggregate;
using Orchestraion.Capabilities.Events;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Capabilities.Commands;

public static class SetSkillTextHandler
{
    public static void Validate(SetSkillTextApi.Command command, Capability? capability)
    {
        if (capability is null)
        {
            throw new CommandValidationException($"Capability {command.Id} not found.");
        }

        if (string.IsNullOrWhiteSpace(command.Markdown))
        {
            throw new CommandValidationException("Skill text is required.");
        }

        if (capability.CurrentCapabilityVersionId is null)
        {
            throw new CommandValidationException(
                "A capability version is required before setting skill text."
            );
        }
    }

    [WolverinePost("/set-skill-text"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(SetSkillTextApi.Command command, Capability capability)
    {
        var against = capability.CurrentCapabilityVersionId!.Value;
        var snapshot = new SkillVersionSnapshot
        {
            Markdown = command.Markdown,
            DerivedAgainstCapabilityVersionId = against,
        };

        if (capability.SkillContentEquals(snapshot))
        {
            return [];
        }

        return
        [
            new SkillTextSet
            {
                Markdown = command.Markdown,
                DerivedAgainstCapabilityVersionId = against,
            },
            new SkillVersionRecorded
            {
                VersionId = Guid.NewGuid(),
                CapabilityId = capability.Id,
                RecordedAt = DateTimeOffset.UtcNow,
                Snapshot = snapshot,
            },
        ];
    }
}
