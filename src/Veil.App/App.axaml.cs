using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Veil.App.Views;

namespace Veil.App;

/// <summary>Avalonia application; the composition root lives in <see cref="Program"/>.</summary>
public sealed partial class App : Application
{
    /// <summary>Gets the service provider built by the host. Null in the XAML previewer.</summary>
    public IServiceProvider? Services { get; init; }

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (Services is not null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Program.RegisterUiThreadExceptionLogging();
            desktop.MainWindow = Services.GetRequiredService<MainWindow>();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
