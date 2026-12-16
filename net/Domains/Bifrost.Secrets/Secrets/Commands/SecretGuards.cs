using Bifrost.Secrets.Aggregate;

namespace Bifrost.Secrets.Commands;

static class SecretGuards
{
    public static Secret Exists(Secret? secret, Guid id)
    {
        if (secret is null || secret.IsDeleted)
        {
            throw new NotFoundException($"Secret {id} not found.");
        }

        return secret;
    }
}
