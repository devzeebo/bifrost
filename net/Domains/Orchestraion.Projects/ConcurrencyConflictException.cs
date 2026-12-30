namespace Orchestraion;

public sealed class ConcurrencyConflictException(string message) : Exception(message);
