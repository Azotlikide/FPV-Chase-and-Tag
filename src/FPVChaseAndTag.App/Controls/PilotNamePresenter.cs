using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FPVChaseAndTag.App.Controls;

/// <summary>Center the visible name in each flight row, allowing for descenders and the heavier local face.</summary>
public sealed class PilotNamePresenter : Decorator
{
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child is not TextBlock name || string.IsNullOrWhiteSpace(name.Text) || arrangeSize.Width < 1)
        {
            return base.ArrangeOverride(arrangeSize);
        }

        var text = new FormattedText(name.Text, CultureInfo.CurrentUICulture, name.FlowDirection,
            new Typeface(name.FontFamily, name.FontStyle, name.FontWeight, name.FontStretch),
            name.FontSize, name.Foreground, VisualTreeHelper.GetDpi(name).PixelsPerDip)
        {
            MaxTextWidth = arrangeSize.Width,
            MaxLineCount = 1,
            Trimming = name.TextTrimming,
        };
        var center = text.Height + text.OverhangAfter - text.Extent / 2;
        var top = Math.Clamp(arrangeSize.Height / 2 - center, 0, Math.Max(0, arrangeSize.Height - name.DesiredSize.Height));
        name.Arrange(new Rect(0, top, arrangeSize.Width, name.DesiredSize.Height));
        return arrangeSize;
    }
}
