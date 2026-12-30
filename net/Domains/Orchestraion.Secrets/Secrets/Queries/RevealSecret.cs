using System.Security.Cryptography;
using Orchestraion.Secrets.Crypto;
using Orchestraion.Secrets.Documents;
using Orchestraion.Secrets.Projections;
using Marten;

namespace Orchestraion.Secrets.Queries;

public static class RevealSecretHandler
{
    public static async Task<RevealSecretApi.Response> Handle(
        RevealSecretApi.Query query,
        IQuerySession session,
        ISecretProtector protector,
        ISecretsTransportKey transport
    )
    {
        var name = SecretNames.Normalize(query.Name);
        var publicKey = RequireCallerPublicKey(query.PublicKey);
        Guid? secretId = null;

        if (query.ProjectId is { } projectId)
        {
            secretId = await ActiveId(session, SecretNames.Key(projectId, name)).ConfigureAwait(false);
        }

        secretId ??= await ActiveId(session, SecretNames.Key(null, name)).ConfigureAwait(false);
        if (secretId is not { } id)
        {
            throw new NotFoundException($"Secret '{name}' not found.");
        }

        var payload =
            await session.LoadAsync<SecretCiphertext>(id)
            ?? throw new NotFoundException($"Secret '{name}' not found.");

        var value = protector.Unprotect(
            id,
            new ProtectedSecret
            {
                Salt = payload.Salt,
                Nonce = payload.Nonce,
                Ciphertext = payload.Ciphertext,
                Tag = payload.Tag,
            }
        );

        return new RevealSecretApi.Response
        {
            Envelope = transport.SealTo(
                publicKey,
                value,
                SecretEnvelopeCrypto.RevealAssociatedData(name, query.ProjectId)
            ),
        };
    }

    static string RequireCallerPublicKey(string? publicKey)
    {
        if (string.IsNullOrWhiteSpace(publicKey))
        {
            throw new CommandValidationException("Public key is required.");
        }

        try
        {
            using var rsa = SecretEnvelopeCrypto.ImportPublicKey(publicKey.Trim());
            return publicKey.Trim();
        }
        catch (Exception ex)
            when (ex is CryptographicException or FormatException or ArgumentException)
        {
            throw new CommandValidationException("Public key is invalid.");
        }
    }

    static async Task<Guid?> ActiveId(IQuerySession session, string key)
    {
        var lookup = await session.LoadAsync<SecretByName.Model>(key).ConfigureAwait(false);
        return lookup is { IsActive: true } ? lookup.SecretId : null;
    }
}
