namespace Orchestraion;

public sealed class CommandValidationException(string detail) : Exception(detail);
