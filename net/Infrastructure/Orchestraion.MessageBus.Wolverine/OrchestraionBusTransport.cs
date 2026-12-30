using Microsoft.Extensions.DependencyInjection;
using Wolverine;
using Wolverine.Configuration;
using Wolverine.Runtime;
using Wolverine.Transports;
using Wolverine.Transports.Sending;

namespace Orchestraion.MessageBus;

sealed class OrchestraionBusTransport : TransportBase<OrchestraionBusEndpoint>
{
    readonly OrchestraionBusEndpoint _endpoint = new();

    public OrchestraionBusTransport()
        : base("orchestraion", "Orchestraion bus", []) { }

    protected override IEnumerable<OrchestraionBusEndpoint> endpoints() => [_endpoint];

    protected override OrchestraionBusEndpoint findEndpointByUri(Uri uri) =>
        uri == _endpoint.Uri
            ? _endpoint
            : throw new ArgumentException($"Unknown orchestraion endpoint '{uri}'.", nameof(uri));
}

/// <summary>The single Wolverine endpoint for <see cref="IOrchestraionBus"/>.</summary>
public sealed class OrchestraionBusEndpoint : Endpoint
{
    public static readonly Uri Address = new("orchestraion://bus");

    public OrchestraionBusEndpoint()
        : base(Address, EndpointRole.Application)
    {
        Mode = EndpointMode.Durable;
    }

    protected override ISender CreateSender(IWolverineRuntime runtime) => new OrchestraionBusSender(runtime);

    public override ValueTask<IListener> BuildListenerAsync(
        IWolverineRuntime runtime,
        IReceiver receiver
    ) => throw new NotSupportedException("Orchestraion bus listening is registered by UseOrchestraionBus.");
}

sealed class OrchestraionBusSender(IWolverineRuntime runtime) : ISender
{
    public bool SupportsNativeScheduledSend => false;
    public Uri Destination { get; } = OrchestraionBusEndpoint.Address;

    public Task<bool> PingAsync() => Task.FromResult(true);

    public async ValueTask SendAsync(Envelope envelope)
    {
        // Durable outbox relays with Data + MessageType and Message null (Wolverine transport model).
        // Broker senders only need envelope.Data; we need the object for IOrchestraionBus.Publish.
        // Same rehydrate path as RabbitMqSender when Message is null (TryDeserializeEnvelope).
        // See: https://wolverinefx.net/guide/messaging/transports/ and HandlerPipeline.TryDeserializeEnvelope
        if (envelope.Message is null)
        {
            var result = await runtime.Pipeline.TryDeserializeEnvelope(envelope).ConfigureAwait(false);
            if (envelope.Message is null)
            {
                throw new InvalidOperationException(
                    $"Envelope has no message after deserialize (MessageType='{envelope.MessageType}', Result={result.GetType().Name})."
                );
            }
        }

        var bus = runtime.Services.GetRequiredService<IOrchestraionBus>();
        await bus.Publish((dynamic)envelope.Message).ConfigureAwait(false);
    }
}
