namespace Orchestraion.DelegateWorkflow.Contracts;

static class ContractText
{
    public static string Required(string? value, string label) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new ContractValidationException($"{label} is required.")
            : value.Trim();

    public static string? Workspace(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (Path.IsPathRooted(trimmed))
        {
            throw new ContractValidationException(
                "Workspace must be a relative path under the workspaces root."
            );
        }

        var segments = trimmed.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(s => s is "." or ".."))
        {
            throw new ContractValidationException($"Workspace '{trimmed}' is not a safe relative path.");
        }

        return string.Join('/', segments);
    }
}
