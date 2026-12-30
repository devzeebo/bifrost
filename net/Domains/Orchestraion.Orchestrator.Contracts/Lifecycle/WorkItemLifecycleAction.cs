namespace Orchestraion.Orchestrator.Contracts;

public enum WorkItemLifecycleAction
{
    Claim,
    Start,
    Succeed,
    Fail,
    Release,
    Cancel,
    BeginExecuting,
    Hold,
    Resume,
}
