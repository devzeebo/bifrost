extern alias Secrets;

using System.Security.Cryptography;
using Secrets::Orchestraion.Secrets.Crypto;
using Shouldly;

namespace Orchestraion.Tests.Secrets;

public class SecretProtectorTests
{
    [Fact]
    public void protect_round_trips_the_cleartext()
    {
        var protector = new SecretProtector("master-key");
        var id = Guid.NewGuid();
        var payload = protector.Protect(id, "github-token");

        protector.Unprotect(id, payload).ShouldBe("github-token");
        payload.Salt.ShouldNotBeNullOrWhiteSpace();
        payload.Nonce.ShouldNotBeNullOrWhiteSpace();
        payload.Ciphertext.ShouldNotBe("github-token");
    }

    [Fact]
    public void protect_uses_a_unique_salt_per_secret()
    {
        var protector = new SecretProtector("master-key");
        var first = protector.Protect(Guid.NewGuid(), "same-value");
        var second = protector.Protect(Guid.NewGuid(), "same-value");

        first.Salt.ShouldNotBe(second.Salt);
        first.Ciphertext.ShouldNotBe(second.Ciphertext);
    }

    [Fact]
    public void unprotect_fails_with_the_wrong_master_key()
    {
        var id = Guid.NewGuid();
        var payload = new SecretProtector("master-key").Protect(id, "github-token");

        Should.Throw<CryptographicException>(() =>
            new SecretProtector("other-key").Unprotect(id, payload)
        );
    }
}
