namespace Orchestraion.WorkerNodes.Events;

public sealed record WorkerDeclaredOnline
{
    public required DateTimeOffset At { get; init; }
}
