namespace Pms.Api.Security;

/// <summary>Role groups used in [Authorize(Roles = …)] attributes.</summary>
public static class Roles
{
    /// <summary>Front-office staff: bookings, check-in/out, guests, billing.</summary>
    public const string FrontDesk = "Admin,Manager,Receptionist";
}
