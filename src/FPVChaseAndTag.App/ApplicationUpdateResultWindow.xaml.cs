using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.Updates;

namespace FPVChaseAndTag.App;

public partial class ApplicationUpdateResultWindow : Window
{
    private const double OuterMargin = 20d;
    private const double IconWidth = 64d;
    private const double IconTextGap = 16d;
    private const double MinimumTextWidth = 120d;
    private const double MaximumTextWidth = 440d;
    private const double MinimumContentHeight = 80d;
    private const double ContentActionGap = 12d;
    private const double ActionHeight = 44d;
    private const double TextMeasurementGuard = 1d;

    internal ApplicationUpdateResultWindow(
        PortableUpdateResult result,
        PendingApplicationUpdateDetails? details,
        bool previewMode = false)
    {
        ArgumentNullException.ThrowIfNull(result);
        _ = details;
        InitializeComponent();
        ApplyResult(result);
        var windowSize = MeasureWindowSize();
        if (previewMode)
        {
            ShowActivated = false;
            IsHitTestVisible = false;
            AppearanceService.ApplyPreviewScale(this, windowSize.Width, windowSize.Height, 100);
        }
        else
        {
            AppearanceService.Register(this, windowSize.Width, windowSize.Height, Close);
        }
    }

    private void ApplyResult(PortableUpdateResult result)
    {
        switch (result.State)
        {
            case PortableUpdateResultState.Installed:
                ResultTitleText.Text = LocalizationService.Get("ApplicationUpdateCompletedTitle");
                ResultMessageText.Text = LocalizationService.Get("ApplicationUpdateCompletedMessage")
                    .Replace("{0}", result.TargetVersion, StringComparison.Ordinal);
                ResultIconSurface.Background = FindBrush("SuccessBrush");
                ShowResultIcon(SuccessIcon);
                break;

            case PortableUpdateResultState.InstalledRelaunchFailed:
                ResultTitleText.Text = LocalizationService.Get("ApplicationUpdateRelaunchFailedTitle");
                ResultMessageText.Text = LocalizationService.Get("ApplicationUpdateRelaunchFailedMessage")
                    .Replace("{0}", result.TargetVersion, StringComparison.Ordinal);
                ResultIconSurface.Background = FindBrush("AccentBrush");
                ShowResultIcon(InformationIcon);
                break;

            default:
                ResultTitleText.Text = LocalizationService.Get("ApplicationUpdateFailedTitle");
                ResultMessageText.Text = LocalizationService.Get("ApplicationUpdateFailedMessage")
                    .Replace("{0}", result.TargetVersion, StringComparison.Ordinal);
                ResultIconSurface.Background = FindBrush("DangerBrush");
                ShowResultIcon(FailureIcon);
                break;
        }
    }

    private void ShowResultIcon(FrameworkElement icon)
    {
        SuccessIcon.Visibility = icon == SuccessIcon ? Visibility.Visible : Visibility.Collapsed;
        InformationIcon.Visibility = icon == InformationIcon ? Visibility.Visible : Visibility.Collapsed;
        FailureIcon.Visibility = icon == FailureIcon ? Visibility.Visible : Visibility.Collapsed;
    }

    private (double Width, double Height) MeasureWindowSize()
    {
        var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
        ResultTitleText.Measure(unbounded);
        ResultMessageText.Measure(unbounded);

        var naturalTextWidth = Math.Max(
            ResultTitleText.DesiredSize.Width,
            ResultMessageText.DesiredSize.Width);
        var textWidth = Math.Clamp(
            Math.Ceiling(naturalTextWidth) + TextMeasurementGuard,
            MinimumTextWidth,
            MaximumTextWidth);
        // Keep the border and caption glyph on whole physical pixels at the
        // canonical 100-percent evidence scale. The one-DIP adjustment also
        // remains within the requested outer-margin tolerance.
        textWidth = Math.Min(MaximumTextWidth, Math.Ceiling(textWidth / 2d) * 2d);

        ResultTextColumn.Width = new GridLength(textWidth);
        ResultTextStack.Width = textWidth;
        ResultTextStack.Measure(new Size(textWidth, double.PositiveInfinity));

        var contentHeight = Math.Max(
            MinimumContentHeight,
            Math.Ceiling(ResultTextStack.DesiredSize.Height));
        var width = (OuterMargin * 2d) + IconWidth + IconTextGap + textWidth;
        var height = (OuterMargin * 2d) + contentHeight + ContentActionGap + ActionHeight;
        return (width, height);
    }

    private Brush FindBrush(string resourceKey) =>
        TryFindResource(resourceKey) as Brush ?? Brushes.Transparent;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
