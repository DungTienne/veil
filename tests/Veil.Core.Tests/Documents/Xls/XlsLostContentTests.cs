using Veil.Core.Documents.Xls;
using Xunit;

namespace Veil.Core.Tests.Documents.Xls;

public sealed class XlsLostContentTests
{
    private static readonly XlsLostContent _none = new(true, 0, 0, 0, 0, 0, 0, 0, false);

    [Fact]
    public void Unknown_IsNotKnownAndHasNothing()
    {
        XlsLostContent unknown = XlsLostContent.Unknown;

        Assert.False(unknown.IsKnown);
        Assert.False(unknown.HasAny);
        Assert.Same(unknown, XlsLostContent.Unknown);
    }

    [Fact]
    public void HasAny_AllZero_IsFalse()
    {
        Assert.False(_none.HasAny);
    }

    [Theory]
    [MemberData(nameof(OneLostKind))]
    public void HasAny_AnyKindFound_IsTrue(XlsLostContent content)
    {
        Assert.True(content.HasAny);
    }

    public static TheoryData<XlsLostContent> OneLostKind() =>
    [
        _none with { Formulas = 1 },
        _none with { Comments = 1 },
        _none with { DrawingObjects = 1 },
        _none with { Hyperlinks = 1 },
        _none with { DataValidations = 1 },
        _none with { DefinedNames = 1 },
        _none with { ChartSheets = 1 },
        _none with { HasMacros = true },
    ];
}
