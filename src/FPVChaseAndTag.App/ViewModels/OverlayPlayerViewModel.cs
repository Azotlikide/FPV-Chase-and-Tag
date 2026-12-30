using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.Core.Gameplay;
using System.Windows.Media;

namespace FPVChaseAndTag.App.ViewModels;

public sealed class OverlayPlayerViewModel : ObservableObject
{
    private PlayerRole _role;

    public required string ParticipantId { get; init; }
    public required string DisplayName { get; init; }

    public ImageSource? AvatarSource { get; init; }

    public bool HasAvatar => AvatarSource is not null;

    public bool IsLocal { get; init; }

    public PlayerRole Role
    {
        get => _role;
        set
        {
            if (SetProperty(ref _role, value))
            {
                OnPropertyChanged(nameof(IsHunter));
                OnPropertyChanged(nameof(RoleAccent));
                OnPropertyChanged(nameof(NameBrush));
            }
        }
    }

    public bool IsHunter => Role == PlayerRole.Hunter;

    public string RoleAccent => IsHunter ? "#FF5263" : "#087FF5";

    public string NameBrush => IsHunter ? "#FF5263" : "#F4F5F7";
}
