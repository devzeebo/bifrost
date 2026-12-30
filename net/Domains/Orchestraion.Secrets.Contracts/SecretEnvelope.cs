namespace Orchestraion.Secrets.Contracts;

/// <summary>
/// Hybrid wire envelope. The AES key is wrapped to the receiver's RSA public key.
/// </summary>
public sealed record SecretEnvelope
{
    public required string KeyId { get; init; }
    public required string WrappedKey { get; init; }
    public required string Nonce { get; init; }
    public required string Ciphertext { get; init; }
    public required string Tag { get; init; }
}
