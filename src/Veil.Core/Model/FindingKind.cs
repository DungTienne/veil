namespace Veil.Core.Model;

/// <summary>The category of sensitive data a <see cref="Finding"/> represents.</summary>
public enum FindingKind
{
    /// <summary>Vietnamese phone number.</summary>
    Phone,

    /// <summary>Email address.</summary>
    Email,

    /// <summary>12-digit citizen identity number (CCCD).</summary>
    CitizenId,

    /// <summary>9-digit legacy identity number (CMND).</summary>
    LegacyId,

    /// <summary>Data matched by a user-defined rule.</summary>
    Custom,

    /// <summary>Bank account number (needs a context keyword).</summary>
    BankAccount,

    /// <summary>Payment card number (13-19 digits, Luhn-valid).</summary>
    PaymentCard,

    /// <summary>Tax code (10 digits, 10 digits plus a 3-digit branch suffix, or 12 digits).</summary>
    TaxCode,

    /// <summary>Passport number.</summary>
    Passport,

    /// <summary>Social insurance number (BHXH, needs a context keyword).</summary>
    SocialInsurance,

    /// <summary>Health insurance card number (BHYT).</summary>
    HealthInsurance,

    /// <summary>Driver license number (GPLX, needs a context keyword).</summary>
    DriverLicense,

    /// <summary>Date of birth (needs a context keyword).</summary>
    DateOfBirth,

    /// <summary>Vehicle license plate.</summary>
    LicensePlate,

    /// <summary>IPv4 or IPv6 address.</summary>
    IpAddress,

    /// <summary>MAC address.</summary>
    MacAddress,

    /// <summary>Technical secret such as an API key, token, private key, password or connection-string password.</summary>
    Secret,
}
