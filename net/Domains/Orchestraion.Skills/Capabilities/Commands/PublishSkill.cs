using Orchestraion.Capabilities.Aggregate;
using Orchestraion.Capabilities.Events;
using Wolverine.Marten;
using MartenEvents = Wolverine.Marten.Events;

namespace Orchestraion.Capabilities.Commands;

public static class PublishSkillHandler
{
    public static void Validate(PublishSkillApi.Command command, Capability? capability)
    {
        if (capability is null)
        {
            throw new CommandValidationException($"Capability {command.Id} not found.");
        }

        if (capability.CurrentSkillVersionId is null)
        {
            throw new CommandValidationException("A saved skill is required before publishing.");
        }

        var draft = capability.DraftSkillSnapshot();
        if (draft is null || !capability.SkillContentEquals(draft))
        {
            throw new CommandValidationException("Save the skill draft before publishing.");
        }
    }

    [WolverinePost("/publish-skill"), EmptyResponse]
    [AggregateHandler]
    public static MartenEvents Handle(PublishSkillApi.Command command, Capability capability)
    {
        var version = capability.CurrentSkillVersionId!.Value;
        if (capability.PublishedSkillVersionId == version)
        {
            return [];
        }

        return [new SkillPublished { VersionId = version }];
    }
}
