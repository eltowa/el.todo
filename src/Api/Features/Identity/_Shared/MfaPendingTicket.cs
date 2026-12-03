using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;

namespace Api.Features.Identity._Shared;

/// <summary>
/// Short-lived, self-contained record of a password-verified login awaiting a
/// second factor. Carried in a protected, HTTP-only cookie between
/// <c>POST /auth/login</c> and <c>POST /auth/login/mfa</c> (or
/// <c>/auth/login/recovery-code</c>).
/// </summary>
public sealed record MfaPendingTicket(Guid UserId, bool RememberBrowser, DateTimeOffset ExpiresAt);

public static class MfaPendingTicketProtector
{
    public const string Purpose = "mfa-pending";

    public static string Protect(IDataProtector protector, MfaPendingTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(protector);
        ArgumentNullException.ThrowIfNull(ticket);

        string payload = JsonSerializer.Serialize(ticket);
        return protector.Protect(payload);
    }

    public static bool TryUnprotect(
        IDataProtector protector,
        string? value,
        DateTimeOffset now,
        out MfaPendingTicket ticket)
    {
        ticket = default!;
        if (protector is null || string.IsNullOrEmpty(value))
        {
            return false;
        }

        string payload;
        try
        {
            payload = protector.Unprotect(value);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return false;
        }

        MfaPendingTicket? decoded;
        try
        {
            decoded = JsonSerializer.Deserialize<MfaPendingTicket>(payload);
        }
        catch (JsonException)
        {
            return false;
        }

        if (decoded is null || decoded.UserId == Guid.Empty || decoded.ExpiresAt <= now)
        {
            return false;
        }

        ticket = decoded;
        return true;
    }
}
