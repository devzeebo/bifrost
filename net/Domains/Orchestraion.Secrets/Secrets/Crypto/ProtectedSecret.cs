namespace Orchestraion.Secrets.Crypto;

public sealed record ProtectedSecret
{
    public required string Salt { get; init; }
    public required string Nonce { get; init; }
    public required string Ciphertext { get; init; }
    public required string Tag { get; init; }
}
