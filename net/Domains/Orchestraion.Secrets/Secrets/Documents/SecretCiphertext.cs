namespace Orchestraion.Secrets.Documents;

/// <summary>Encrypted payload for a secret. Overwritten on replace and removed on delete.</summary>
public sealed class SecretCiphertext
{
    public Guid Id { get; set; }
    public string Salt { get; set; } = "";
    public string Nonce { get; set; } = "";
    public string Ciphertext { get; set; } = "";
    public string Tag { get; set; } = "";
}
