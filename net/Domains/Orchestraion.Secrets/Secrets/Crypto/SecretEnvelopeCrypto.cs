using System.Security.Cryptography;
using System.Text;
using Orchestraion.Secrets.Contracts;

namespace Orchestraion.Secrets.Crypto;

public static class SecretEnvelopeCrypto
{
    public const string Algorithm = "RSA-OAEP-256";
    public const int ModulusBits = 2048;
    public const int AesKeySize = 32;
    public const int NonceSize = 12;
    public const int TagSize = 16;

    public static RSA CreateKey() => RSA.Create(ModulusBits);

    public static string ExportPublicKey(RSA rsa) =>
        Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo());

    public static string KeyId(string publicKey)
    {
        var spki = Convert.FromBase64String(publicKey);
        return Convert.ToBase64String(SHA256.HashData(spki));
    }

    public static string CreateAssociatedData(Guid secretId) => $"create:{secretId:D}";

    public static string SetAssociatedData(Guid secretId) => $"set:{secretId:D}";

    public static string RevealAssociatedData(string name, Guid? projectId) =>
        $"reveal:{name}:{projectId?.ToString("D") ?? ""}";

    public static SecretEnvelope Seal(string publicKey, string value, string associatedData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKey);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(associatedData);

        var aesKey = RandomNumberGenerator.GetBytes(AesKeySize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plaintext = Encoding.UTF8.GetBytes(value);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        try
        {
            using var aes = new AesGcm(aesKey, TagSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(associatedData));

            using var rsa = ImportPublicKey(publicKey);
            var wrapped = rsa.Encrypt(aesKey, RSAEncryptionPadding.OaepSHA256);
            return new SecretEnvelope
            {
                KeyId = KeyId(publicKey),
                WrappedKey = Convert.ToBase64String(wrapped),
                Nonce = Convert.ToBase64String(nonce),
                Ciphertext = Convert.ToBase64String(ciphertext),
                Tag = Convert.ToBase64String(tag),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(aesKey);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static string Open(RSA privateKey, SecretEnvelope envelope, string associatedData)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(associatedData);

        var wrapped = Convert.FromBase64String(envelope.WrappedKey);
        var nonce = Convert.FromBase64String(envelope.Nonce);
        var ciphertext = Convert.FromBase64String(envelope.Ciphertext);
        var tag = Convert.FromBase64String(envelope.Tag);
        var aesKey = privateKey.Decrypt(wrapped, RSAEncryptionPadding.OaepSHA256);
        var plaintext = new byte[ciphertext.Length];

        try
        {
            if (aesKey.Length != AesKeySize)
            {
                throw new CryptographicException("Wrapped key length is invalid.");
            }

            using var aes = new AesGcm(aesKey, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, Encoding.UTF8.GetBytes(associatedData));
            return Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(aesKey);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static RSA ImportPublicKey(string publicKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKey);

        var rsa = RSA.Create();
        try
        {
            rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            if (rsa.KeySize < ModulusBits)
            {
                throw new CryptographicException("Public key is too small.");
            }

            return rsa;
        }
        catch
        {
            rsa.Dispose();
            throw;
        }
    }
}
