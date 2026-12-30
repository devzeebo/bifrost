using System.Security.Cryptography;
using Orchestraion.Secrets.Contracts;

namespace Orchestraion.Secrets.Crypto;

public sealed class SecretsTransportKey : ISecretsTransportKey, IDisposable
{
    public string KeyId { get; }
    public string Algorithm => SecretEnvelopeCrypto.Algorithm;
    public string PublicKey { get; }

    public string Open(SecretEnvelope envelope, string associatedData)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (!string.Equals(envelope.KeyId, KeyId, StringComparison.Ordinal))
        {
            throw new CryptographicException("Secret envelope key id does not match the server key.");
        }

        return SecretEnvelopeCrypto.Open(_rsa, envelope, associatedData);
    }

    public SecretEnvelope SealTo(string publicKey, string value, string associatedData) =>
        SecretEnvelopeCrypto.Seal(publicKey, value, associatedData);

    public void Dispose() => _rsa.Dispose();

    readonly RSA _rsa;

    public SecretsTransportKey()
    {
        _rsa = SecretEnvelopeCrypto.CreateKey();
        PublicKey = SecretEnvelopeCrypto.ExportPublicKey(_rsa);
        KeyId = SecretEnvelopeCrypto.KeyId(PublicKey);
    }
}
