namespace Orchestraion.Orchestrator.Contracts;

public sealed class ContractValidationException(string detail) : Exception(detail);
