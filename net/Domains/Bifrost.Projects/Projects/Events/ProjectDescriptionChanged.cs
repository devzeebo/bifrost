namespace Bifrost.Projects.Events;

public sealed record ProjectDescriptionChanged
{
    public string Description { get; init; } = "";
}
