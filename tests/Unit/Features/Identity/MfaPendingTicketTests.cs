using Api.Features.Identity._Shared;

using Microsoft.AspNetCore.DataProtection;

using Xunit;

namespace Unit.Features.Identity;

public sealed class MfaPendingTicketTests
{
    private static IDataProtector Protector() =>
        new EphemeralDataProtectionProvider().CreateProtector(MfaPendingTicketProtector.Purpose);

    [Fact]
    public void RoundTripsTicket()
    {
        IDataProtector protector = Protector();
        var now = DateTimeOffset.Parse("2026-12-02T10:00:00Z");
        var ticket = new MfaPendingTicket(Guid.CreateVersion7(), true, now.AddMinutes(5));

        string value = MfaPendingTicketProtector.Protect(protector, ticket);

        Assert.True(MfaPendingTicketProtector.TryUnprotect(protector, value, now, out MfaPendingTicket decoded));
        Assert.Equal(ticket, decoded);
    }

    [Fact]
    public void RejectsExpiredTicket()
    {
        IDataProtector protector = Protector();
        var now = DateTimeOffset.Parse("2026-12-02T10:00:00Z");
        var ticket = new MfaPendingTicket(Guid.CreateVersion7(), false, now.AddMinutes(-1));

        string value = MfaPendingTicketProtector.Protect(protector, ticket);

        Assert.False(MfaPendingTicketProtector.TryUnprotect(protector, value, now, out _));
    }

    [Fact]
    public void RejectsTamperedTicket()
    {
        IDataProtector protector = Protector();
        var now = DateTimeOffset.Parse("2026-12-02T10:00:00Z");
        var ticket = new MfaPendingTicket(Guid.CreateVersion7(), false, now.AddMinutes(5));

        string value = MfaPendingTicketProtector.Protect(protector, ticket) + "x";

        Assert.False(MfaPendingTicketProtector.TryUnprotect(protector, value, now, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-protected-value")]
    public void RejectsMissingOrMalformedTicket(string? value)
    {
        Assert.False(MfaPendingTicketProtector.TryUnprotect(Protector(), value, DateTimeOffset.UtcNow, out _));
    }
}
