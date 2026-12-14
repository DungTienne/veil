using Avalonia.Styling;
using Veil.App.Services;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.Services;

public sealed class ThemeServiceTests
{
    [Theory]
    [InlineData(ThemePreference.System, "Default")]
    [InlineData(ThemePreference.Light, "Light")]
    [InlineData(ThemePreference.Dark, "Dark")]
    public void ToVariant_MapsThePreference(ThemePreference preference, string expected) =>
        Assert.Equal(expected, ThemeService.ToVariant(preference).Key.ToString());

    [Fact]
    public void ToVariant_SystemFollowsTheOperatingSystem() =>
        Assert.Same(ThemeVariant.Default, ThemeService.ToVariant(ThemePreference.System));

    [Fact]
    public void Apply_WithoutAnApplication_DoesNothing()
    {
        var service = new ThemeService();

        service.Apply(ThemePreference.Dark);

        Assert.Same(ThemeVariant.Default, service.Current);
    }
}
