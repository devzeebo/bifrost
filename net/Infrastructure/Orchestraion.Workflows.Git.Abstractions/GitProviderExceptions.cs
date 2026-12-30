namespace Orchestraion.Workflows.Git;

public sealed class GitConflictException(string message) : Exception(message);

public sealed class GitNotFoundException(string message) : Exception(message);
