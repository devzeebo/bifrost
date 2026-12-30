using System.Reflection;
using Orchestraion.Rpc;

namespace Orchestraion.MessageBus;

/// <summary>Plane-side <see cref="IOrchestraionBus"/> that talks to the provider over RPC.</summary>
sealed class RpcOrchestraionBus(IRpc<IBusTransport> transport) : IOrchestraionBus
{
    public async Task<TResponse> Request<TRequest, TResponse>(
        TRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        var reply = await transport
            .Object.Send(
                new BusMessage
                {
                    MessageType = BusJson.MessageTypeOf(typeof(TRequest)),
                    Payload = BusJson.Serialize(request),
                    Address = AddressOf(request),
                    CorrelationId = Guid.NewGuid().ToString("N"),
                },
                cancellationToken
            )
            .ConfigureAwait(false);

        if (reply.Error is not null)
        {
            throw new BusException(reply.Error);
        }

        if (reply.Payload is null)
        {
            if (typeof(TResponse) == typeof(Unit) || typeof(TResponse) == typeof(object))
            {
                return default!;
            }

            throw new BusException(
                new BusError
                {
                    Code = BusErrorCodes.Internal,
                    Message = $"Empty reply for '{typeof(TRequest).Name}'.",
                }
            );
        }

        return BusJson.Deserialize<TResponse>(reply.Payload);
    }

    public async Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(@event);
        await transport
            .Object.Publish(
                new BusMessage
                {
                    MessageType = BusJson.MessageTypeOf(typeof(TEvent)),
                    Payload = BusJson.Serialize(@event),
                    CorrelationId = Guid.NewGuid().ToString("N"),
                }
            )
            .ConfigureAwait(false);
    }

    static string AddressOf<TRequest>(TRequest request)
    {
        var container = ContainerOf(typeof(TRequest));
        if (request is INodeAffinity { Node: { } node } && !string.IsNullOrWhiteSpace(node))
        {
            return $"{container}:{node}";
        }

        return container;
    }

    static string ContainerOf(Type type)
    {
        var marked = type.DeclaringType ?? type;
        var attribute =
            marked.GetCustomAttribute<BusAddressAttribute>()
            ?? type.GetCustomAttribute<BusAddressAttribute>();
        if (attribute is null)
        {
            throw new InvalidOperationException(
                $"'{type.Name}' has no {nameof(BusAddressAttribute)}."
            );
        }

        return attribute.Container;
    }
}

/// <summary>Thrown when a <see cref="BusReply"/> carries an error.</summary>
public sealed class BusException(BusError error) : Exception(error.Message)
{
    public BusError Error { get; } = error ?? throw new ArgumentNullException(nameof(error));
}
