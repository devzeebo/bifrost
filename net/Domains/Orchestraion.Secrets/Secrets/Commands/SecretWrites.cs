using System.Security.Cryptography;
using Orchestraion.Secrets.Contracts;
using Orchestraion.Secrets.Crypto;

namespace Orchestraion.Secrets.Commands;

static class SecretWrites
{
    public static string Open(
        ISecretsTransportKey transport,
        string? value,
        SecretEnvelope? envelope,
        string associatedData
    )
    {
        if (!string.IsNullOrEmpty(value))
        {
            throw new CommandValidationException("Secret value must be sent as an envelope.");
        }

        if (envelope is null)
        {
            throw new CommandValidationException("Secret envelope is required.");
        }

        string cleartext;
        try
        {
            cleartext = transport.Open(envelope, associatedData);
        }
        catch (Exception ex)
            when (ex is CryptographicException or FormatException or ArgumentException)
        {
            throw new CommandValidationException("Secret envelope could not be opened.");
        }

        return SecretNames.RequireValue(cleartext);
    }
}
