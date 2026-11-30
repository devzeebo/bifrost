using Bifrost.MessageBus;

namespace Bifrost.Skills.Contracts;

[BusAddress("skills")]
public static class PublishSkillApi
{
    public sealed record Command
    {
        public required Guid Id { get; init; }
    }
}
