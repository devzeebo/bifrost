using Orchestraion.Secrets.Contracts;

namespace Orchestraion.Secrets.Crypto;

public interface ISecretsTransportKey
{
    string KeyId { get; }
    string Algorithm { get; }
    string PublicKey { get; }

    string Open(SecretEnvelope envelope, string associatedData);

    SecretEnvelope SealTo(string publicKey, string value, string associatedData);
}
