namespace Orchestraion.Secrets;

public static class SecretNames
{
    public const int MaxValueBytes = 64 * 1024;

    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new CommandValidationException("Name is required.");
        }

        return name.Trim();
    }

    public static string RequireValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new CommandValidationException("Value is required.");
        }

        var bytes = System.Text.Encoding.UTF8.GetByteCount(value);
        if (bytes > MaxValueBytes)
        {
            throw new CommandValidationException($"Value must be at most {MaxValueBytes} bytes.");
        }

        return value;
    }

    public static string Key(Guid? projectId, string name) =>
        projectId is { } id ? $"{id:D}:{name}" : $"global:{name}";
}
