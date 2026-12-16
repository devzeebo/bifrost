namespace Bifrost.Secrets.Events;

public sealed record SecretValueChanged
{
    public required DateTimeOffset UpdatedAt { get; init; }
}
