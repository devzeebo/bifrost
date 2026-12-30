namespace Orchestraion.Secrets.Crypto;

public interface ISecretProtector
{
    ProtectedSecret Protect(Guid secretId, string value);

    string Unprotect(Guid secretId, ProtectedSecret payload);
}
