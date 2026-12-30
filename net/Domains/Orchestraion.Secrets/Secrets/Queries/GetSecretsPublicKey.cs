using Orchestraion.Secrets.Crypto;

namespace Orchestraion.Secrets.Queries;

public static class GetSecretsPublicKeyHandler
{
    [WolverineQuery("/get-secrets-public-key")]
    public static GetSecretsPublicKeyApi.Response Handle(
        GetSecretsPublicKeyApi.Query query,
        ISecretsTransportKey transport
    ) =>
        new()
        {
            KeyId = transport.KeyId,
            Algorithm = transport.Algorithm,
            PublicKey = transport.PublicKey,
        };
}
