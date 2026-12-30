namespace Orchestraion.MessageBus;

/// <summary>App-facing message bus used by a bounded-context host.</summary>
public interface IOrchestraionBus
{
    Task<TResponse> Request<TRequest, TResponse>(
        TRequest request,
        CancellationToken cancellationToken = default
    );

    Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default);
}
