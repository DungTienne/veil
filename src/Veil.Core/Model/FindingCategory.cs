namespace Veil.Core.Model;

/// <summary>The group a <see cref="FindingKind"/> belongs to; the UI shows kinds grouped and colored by category.</summary>
public enum FindingCategory
{
    /// <summary>Ways to reach a person: phone number and email.</summary>
    Contact,

    /// <summary>Identity and registration documents: citizen ID, passport, tax code, insurance numbers, driver license.</summary>
    Identity,

    /// <summary>Bank accounts and payment cards.</summary>
    Finance,

    /// <summary>Everything else that is built in: date of birth, license plate, network addresses, secrets.</summary>
    Other,

    /// <summary>Data matched by user-defined rules.</summary>
    Custom,
}
