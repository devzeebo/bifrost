namespace Orchestraion;

public sealed class NotFoundException(string detail) : Exception(detail);
