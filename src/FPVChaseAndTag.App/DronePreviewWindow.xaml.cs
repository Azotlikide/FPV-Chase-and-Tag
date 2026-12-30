using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;

namespace FPVChaseAndTag.App;

public partial class DronePreviewWindow : Window
{
    private const double DesignWidth = 264d;
    private const double DesignHeight = 324d;
    private ParticipantViewModel? _participant;

    internal DronePreviewWindow(
        ParticipantViewModel participant,
        bool previewMode = false)
    {
        InitializeComponent();
        SetParticipant(participant);
        if (previewMode)
        {
            ShowActivated = false;
            IsHitTestVisible = false;
            AppearanceService.ApplyPreviewScale(this, DesignWidth, DesignHeight, 100);
        }
        else
        {
            AppearanceService.Register(this, DesignWidth, DesignHeight, Close);
        }
    }

    internal void SetParticipant(ParticipantViewModel participant)
    {
        ArgumentNullException.ThrowIfNull(participant);
        if (ReferenceEquals(_participant, participant))
        {
            UpdateTitle();
            return;
        }
        if (_participant is not null)
        {
            _participant.PropertyChanged -= ParticipantPropertyChanged;
        }
        _participant = participant;
        DataContext = participant;
        participant.PropertyChanged += ParticipantPropertyChanged;
        UpdateTitle();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_participant is not null)
        {
            _participant.PropertyChanged -= ParticipantPropertyChanged;
            _participant = null;
        }
        DataContext = null;
        base.OnClosed(e);
    }

    private void ParticipantPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_participant is null)
        {
            return;
        }
        if (e.PropertyName is nameof(ParticipantViewModel.HasPreviewImage) &&
            !_participant.HasPreviewImage)
        {
            Close();
            return;
        }
        if (e.PropertyName is nameof(ParticipantViewModel.DroneDisplayText))
        {
            UpdateTitle();
        }
    }

    private void UpdateTitle()
    {
        var displayName = _participant?.DroneDisplayText ??
            LocalizationService.Get("DroneProfileWaiting");
        Title = LocalizationService.Get("DronePreviewWindowTitleFormat")
            .Replace("{0}", displayName, StringComparison.Ordinal);
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
