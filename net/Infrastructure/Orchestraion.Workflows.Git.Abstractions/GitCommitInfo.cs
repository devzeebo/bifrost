namespace Orchestraion.Workflows.Git;

public sealed record GitCommitInfo(
    string Sha,
    string Message,
    string Author,
    DateTimeOffset Timestamp
);
