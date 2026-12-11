namespace Veil.Core.Model;

/// <summary>How a detected value is replaced in the output.</summary>
public enum RedactionMethod
{
    /// <summary>Delete the value.</summary>
    Remove,

    /// <summary>Replace every character with a mask character.</summary>
    MaskAll,

    /// <summary>Mask part of the value and keep the rest visible.</summary>
    MaskPartial,

    /// <summary>Replace with a fixed label.</summary>
    Label,

    /// <summary>Replace with a consistent numbered pseudonym such as <c>[SĐT_001]</c>.</summary>
    Pseudonym,

    /// <summary>Replace with realistic fake data.</summary>
    Fake,
}
