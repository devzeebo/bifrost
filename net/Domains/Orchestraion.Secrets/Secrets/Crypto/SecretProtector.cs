using System.Security.Cryptography;
using System.Text;

namespace Orchestraion.Secrets.Crypto;

public sealed class SecretProtector : ISecretProtector
{
    public const int SaltSize = 16;
    public const int NonceSize = 12;
    public const int TagSize = 16;
    public const int KeySize = 32;
    public const int Iterations = 100_000;

    public ProtectedSecret Protect(Guid secretId, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plaintext = Encoding.UTF8.GetBytes(value);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        var key = DeriveKey(salt);

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData(secretId));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }

        return new ProtectedSecret
        {
            Salt = Convert.ToBase64String(salt),
            Nonce = Convert.ToBase64String(nonce),
            Ciphertext = Convert.ToBase64String(ciphertext),
            Tag = Convert.ToBase64String(tag),
        };
    }

    public string Unprotect(Guid secretId, ProtectedSecret payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var salt = Convert.FromBase64String(payload.Salt);
        var nonce = Convert.FromBase64String(payload.Nonce);
        var ciphertext = Convert.FromBase64String(payload.Ciphertext);
        var tag = Convert.FromBase64String(payload.Tag);
        var plaintext = new byte[ciphertext.Length];
        var key = DeriveKey(salt);

        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, AssociatedData(secretId));
            return Encoding.UTF8.GetString(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    readonly byte[] _masterKey;

    public SecretProtector(string masterKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(masterKey);
        _masterKey = Encoding.UTF8.GetBytes(masterKey);
    }

    byte[] DeriveKey(byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(_masterKey, salt, Iterations, HashAlgorithmName.SHA256, KeySize);

    static byte[] AssociatedData(Guid secretId) => secretId.ToByteArray();
}
