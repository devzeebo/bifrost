using Orchestraion.Secrets.Aggregate;

namespace Orchestraion.Secrets.Commands;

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
