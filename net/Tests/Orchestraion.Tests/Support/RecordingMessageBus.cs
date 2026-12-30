using System.Reflection;

namespace Orchestraion.Tests.Support;

class RecordingMessageBus : DispatchProxy
{
    public List<object> Published { get; } = [];

    public static (Wolverine.IMessageBus Bus, RecordingMessageBus Recorder) Create()
    {
        var bus = DispatchProxy.Create<Wolverine.IMessageBus, RecordingMessageBus>();
        return (bus, (RecordingMessageBus)(object)bus);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name is "PublishAsync")
        {
            Published.Add(args![0]!);
            return ValueTask.CompletedTask;
        }

        throw new NotImplementedException(targetMethod?.Name);
    }
}
