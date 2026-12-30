using Orchestraion.Projects.Aggregate;

namespace Orchestraion.Projects.Commands;

static class ProjectGuards
{
    /// <summary>The project exists; archived projects are still readable and restorable.</summary>
    public static Project Exists(Project? project, Guid id) =>
        project ?? throw new NotFoundException($"Project {id} not found.");

    /// <summary>The project exists and accepts edits.</summary>
    public static Project Editable(Project? project, Guid id)
    {
        var existing = Exists(project, id);
        if (existing.IsArchived)
        {
            throw new CommandValidationException($"Project {id} is archived.");
        }

        return existing;
    }
}
