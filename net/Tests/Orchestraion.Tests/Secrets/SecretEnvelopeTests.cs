extern alias Secrets;

using System.Security.Cryptography;
using Secrets::Orchestraion.Secrets.Crypto;
using Shouldly;

namespace Orchestraion.Tests.Secrets;

public class SecretEnvelopeTests
{
    [Fact]
    public void seal_round_trips_the_cleartext()
    {
        using var rsa = SecretEnvelopeCrypto.CreateKey();
        var publicKey = SecretEnvelopeCrypto.ExportPublicKey(rsa);
        const string value = "github-token";
        const string aad = "create:11111111-1111-1111-1111-111111111111";

        var envelope = SecretEnvelopeCrypto.Seal(publicKey, value, aad);

        SecretEnvelopeCrypto.Open(rsa, envelope, aad).ShouldBe(value);
        envelope.Ciphertext.ShouldNotBe(value);
        envelope.KeyId.ShouldBe(SecretEnvelopeCrypto.KeyId(publicKey));
    }

    [Fact]
    public void open_fails_with_the_wrong_private_key()
    {
        using var recipient = SecretEnvelopeCrypto.CreateKey();
        using var other = SecretEnvelopeCrypto.CreateKey();
        var envelope = SecretEnvelopeCrypto.Seal(
            SecretEnvelopeCrypto.ExportPublicKey(recipient),
            "github-token",
            "reveal:github-token:"
        );

        Should.Throw<CryptographicException>(() =>
            SecretEnvelopeCrypto.Open(other, envelope, "reveal:github-token:")
        );
    }

    [Fact]
    public void open_fails_when_the_tag_is_tampered()
    {
        using var rsa = SecretEnvelopeCrypto.CreateKey();
        var envelope = SecretEnvelopeCrypto.Seal(
            SecretEnvelopeCrypto.ExportPublicKey(rsa),
            "github-token",
            "set:11111111-1111-1111-1111-111111111111"
        );
        var tag = Convert.FromBase64String(envelope.Tag);
        tag[0] ^= 0x01;
        var tampered = envelope with { Tag = Convert.ToBase64String(tag) };

        Should.Throw<CryptographicException>(() =>
            SecretEnvelopeCrypto.Open(rsa, tampered, "set:11111111-1111-1111-1111-111111111111")
        );
    }

    [Fact]
    public void open_fails_when_additional_data_does_not_match()
    {
        using var rsa = SecretEnvelopeCrypto.CreateKey();
        var envelope = SecretEnvelopeCrypto.Seal(
            SecretEnvelopeCrypto.ExportPublicKey(rsa),
            "github-token",
            "create:11111111-1111-1111-1111-111111111111"
        );

        Should.Throw<CryptographicException>(() =>
            SecretEnvelopeCrypto.Open(rsa, envelope, "set:11111111-1111-1111-1111-111111111111")
        );
    }
}
