using System.Windows;
using System.Windows.Controls;
using FPVChaseAndTag.App.ViewModels;

namespace FPVChaseAndTag.App.Views;

public partial class ParticipantListView : UserControl
{
    private DronePreviewWindow? _dronePreviewWindow;

    public ParticipantListView()
    {
        InitializeComponent();
    }

    internal void ScrollToTopForPreview()
    {
        ParticipantsScrollViewer.CanContentScroll = false;
        ParticipantsScrollViewer.UpdateLayout();
        ParticipantsScrollViewer.ScrollToVerticalOffset(0d);
        ParticipantsScrollViewer.UpdateLayout();
    }

    internal void ScrollToBottomForPreview()
    {
        ParticipantsScrollViewer.CanContentScroll = false;
        ParticipantsScrollViewer.UpdateLayout();
        ParticipantsScrollViewer.ScrollToVerticalOffset(ParticipantsScrollViewer.ScrollableHeight);
        ParticipantsScrollViewer.UpdateLayout();
    }

    private void OpenDronePreview(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement
            {
                DataContext: ParticipantViewModel
                {
                    HasPreviewImage: true,
                } participant,
            })
        {
            return;
        }

        if (_dronePreviewWindow is null)
        {
            var previewWindow = new DronePreviewWindow(participant)
            {
                Owner = Window.GetWindow(this),
            };
            previewWindow.Closed += (_, _) =>
            {
                if (ReferenceEquals(_dronePreviewWindow, previewWindow))
                {
                    _dronePreviewWindow = null;
                }
            };
            _dronePreviewWindow = previewWindow;
            previewWindow.Show();
            return;
        }

        _dronePreviewWindow.SetParticipant(participant);
        if (_dronePreviewWindow.WindowState == WindowState.Minimized)
        {
            _dronePreviewWindow.WindowState = WindowState.Normal;
        }
        _dronePreviewWindow.Activate();
    }
}
