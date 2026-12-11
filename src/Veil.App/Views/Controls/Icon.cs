using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Veil.App.Views.Controls;

/// <summary>
/// Draws a Fluent icon (see Resources/Icons.axaml). The geometry lives on a 20 x 20 grid and is scaled to the
/// control's size, so icons keep their proportions at 16 or 24. The color follows <see cref="Foreground"/>,
/// which is inherited, so an icon inside a button or a chip takes the color of its parent.
/// </summary>
public sealed class Icon : Control
{
    /// <summary>Defines the <see cref="Data"/> property.</summary>
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<Icon, Geometry?>(nameof(Data));

    /// <summary>Defines the <see cref="Foreground"/> property.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Icon>();

    private const double DesignSize = 20;

    static Icon() => AffectsRender<Icon>(DataProperty, ForegroundProperty);

    /// <summary>Gets or sets the icon geometry.</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>Gets or sets the brush the icon is filled with.</summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(DesignSize, DesignSize);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (Data is null)
        {
            return;
        }

        var scale = Math.Min(Bounds.Width, Bounds.Height) / DesignSize;
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawGeometry(Foreground, null, Data);
        }
    }
}
