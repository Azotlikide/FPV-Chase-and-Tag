using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FPVChaseAndTag.App;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;

namespace FPVChaseAndTag.UiPreview;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--render-previews", var outputDirectory])
        {
            LocalizationService.Initialize();
            AppearanceService.Initialize();
            Shutdown(await UiPreviewRenderer.RenderAsync(outputDirectory) ? 0 : 1);
            return;
        }

        if (e.Args is ["--render-latency-variants", var outputPath])
        {
            LocalizationService.Initialize();
            AppearanceService.Initialize();
            Shutdown(await UiPreviewRenderer.RenderLatencyVariantsAsync(outputPath) ? 0 : 1);
            return;
        }

        if (e.Args is ["--render-interaction-previews", var interactionDirectory])
        {
            LocalizationService.Initialize();
            AppearanceService.Initialize();
            Shutdown(await UiPreviewRenderer.RenderInteractionsAsync(interactionDirectory) ? 0 : 1);
            return;
        }

        if (e.Args is ["--render-display-catalog", var catalogOutputDirectory])
        {
            LocalizationService.Initialize();
            AppearanceService.Initialize();
            Shutdown(await UiPreviewRenderer.RenderDisplayCatalogAsync(catalogOutputDirectory) ? 0 : 1);
            return;
        }

        if (e.Args is ["--render-hud-previews", var hudDirectory])
        {
            LocalizationService.Initialize();
            AppearanceService.Initialize();
            Shutdown(await UiPreviewRenderer.RenderAsync(hudDirectory, hudOnly: true) ? 0 : 1);
            return;
        }

        if (e.Args is ["--interactive"])
        {
            LocalizationService.Initialize();
            AppearanceService.Initialize();
            var window = new MainWindow(persistSettings: false, enforceTelemetrySetup: false);
            ((MainViewModel)window.DataContext).SetConnectedSessionForPreview();

            var productContent = (UIElement)window.Content;
            window.Content = null;
            var root = new Grid();
            root.Children.Add(productContent);
            var safetyLabel = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(230, 115, 28, 38)),
                CornerRadius = new CornerRadius(5),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 0, 0),
                Padding = new Thickness(7, 2, 7, 2),
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = "SIMULATION / DEMO · TEST-ONLY",
                    Foreground = Brushes.White,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                },
            };
            Panel.SetZIndex(safetyLabel, int.MaxValue);
            root.Children.Add(safetyLabel);
            window.Content = root;
            MainWindow = window;
            window.Closed += (_, _) => Shutdown(0);
            window.Show();
            window.OpenSettingsPopupForPreview();
            return;
        }

        Shutdown(2);
    }
}
