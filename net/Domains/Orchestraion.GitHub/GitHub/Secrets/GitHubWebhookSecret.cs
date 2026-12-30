using System.Security.Cryptography;
using System.Text;
using Orchestraion.MessageBus;
using Orchestraion.Secrets.Contracts;

namespace Orchestraion.GitHub.Secrets;

/// <summary>
/// Reveals <c>github-webhook-secret</c> over the bus and opens the envelope here.
/// This service does not reference the Secrets domain assembly.
/// </summary>
sealed class GitHubWebhookSecret(IOrchestraionBus bus)
{
    public async Task<string?> Reveal(CancellationToken cancellationToken = default)
    {
        using var rsa = RSA.Create(2048);
        var publicKey = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo());
        RevealSecretApi.Response response;
        try
        {
            response = await bus.Request<RevealSecretApi.Query, RevealSecretApi.Response>(
                new RevealSecretApi.Query
                {
                    Name = GitHubMatch.WebhookSecretName,
                    PublicKey = publicKey,
                },
                cancellationToken
            );
        }
        catch (BusException)
        {
            return null;
        }

        try
        {
            return Open(rsa, response.Envelope, $"reveal:{GitHubMatch.WebhookSecretName}:");
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    static string Open(RSA privateKey, SecretEnvelope envelope, string associatedData)
    {
        var wrapped = Convert.FromBase64String(envelope.WrappedKey);
        var nonce = Convert.FromBase64String(envelope.Nonce);
        var ciphertext = Convert.FromBase64String(envelope.Ciphertext);
        var tag = Convert.FromBase64String(envelope.Tag);
        var aesKey = privateKey.Decrypt(wrapped, RSAEncryptionPadding.OaepSHA256);
        var plaintext = new byte[ciphertext.Length];
        try
        {
            if (aesKey.Length != 32)
            {
                throw new CryptographicException("Wrapped key length is invalid.");
            }

            using var aes = new AesGcm(aesKey, 16);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, Encoding.UTF8.GetBytes(associatedData));
            return Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(aesKey);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
