using Veil.App.Resources;
using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Xunit;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>The items of the drop-downs of the review read as their text (what a screen reader says for the selected item).</summary>
public sealed class ChoiceTextTests
{
    [Fact]
    public void OverrideChoice_ToString_IsTheText()
    {
        Assert.All(OverrideChoice.All, choice => Assert.Equal(choice.Text, choice.ToString()));
        Assert.Equal(Strings.Review_Method_Remove_Text, OverrideChoice.For(RedactionMethod.Remove).ToString());
    }

    [Fact]
    public void SheetChoice_ToString_IsTheText() =>
        Assert.Equal("Tất cả sheet", new SheetChoice(null, "Tất cả sheet").ToString());

    [Fact]
    public void ConfidenceChoice_ToString_IsTheText() =>
        Assert.Equal(Strings.Review_Confidence_High_Text, new ConfidenceChoice(ReviewConfidenceFilter.High, Strings.Review_Confidence_High_Text).ToString());

    [Fact]
    public void AllFilesEntry_ToString_IsTheName() =>
        Assert.Equal(Strings.Review_Files_All_Text, new ReviewFileItemViewModel().ToString());
}
