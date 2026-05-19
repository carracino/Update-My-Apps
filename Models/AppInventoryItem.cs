using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace UpdateMyApps.Models;

public sealed class AppInventoryItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _status = "Installed";

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; set; } = "";

    public string? PackageId { get; set; }

    public string InstalledVersion { get; set; } = "";

    public string? AvailableVersion { get; set; }

    public string? Publisher { get; set; }

    public string Source { get; set; } = "Registry";

    public string? UpdateUrl { get; set; }

    public bool IsUpdateAvailable => !string.IsNullOrWhiteSpace(AvailableVersion);

    public bool CanUseWinget => !string.IsNullOrWhiteSpace(PackageId)
        && !string.Equals(Source, "Registry", StringComparison.OrdinalIgnoreCase);

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
            }
        }
    }

    public string Status
    {
        get => _status;
        set
        {
            if (_status != value)
            {
                _status = value;
                OnPropertyChanged();
            }
        }
    }

    public void MarkUpdated(string availableVersion, string source)
    {
        AvailableVersion = availableVersion;
        Source = source;
        Status = "Update available";
        IsSelected = true;
        OnPropertyChanged(nameof(AvailableVersion));
        OnPropertyChanged(nameof(IsUpdateAvailable));
        OnPropertyChanged(nameof(CanUseWinget));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        if (propertyName is not null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
