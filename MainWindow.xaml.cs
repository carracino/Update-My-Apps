using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using UpdateMyApps.Models;
using UpdateMyApps.Services;

namespace UpdateMyApps;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private readonly AppInventoryService _inventoryService = new();
    private readonly AppUpdateService _updateService = new();
    private bool _isBusy;

    public MainWindow()
    {
        InitializeComponent();
        Apps = new ObservableCollection<AppInventoryItem>();
        AppsView = CollectionViewSource.GetDefaultView(Apps);
        AppsView.Filter = FilterApp;
        DataContext = this;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<AppInventoryItem> Apps { get; }

    public ICollectionView AppsView { get; }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await RefreshInventoryAsync();
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await RefreshInventoryAsync();
    }

    private async void UpdateSelectedButton_Click(object sender, RoutedEventArgs e)
    {
        await UpdateAppsAsync(Apps.Where(app => app.IsSelected && app.IsUpdateAvailable).ToList());
    }

    private async void UpdateAllButton_Click(object sender, RoutedEventArgs e)
    {
        var apps = Apps.Where(app => app.IsUpdateAvailable).ToList();
        foreach (var app in apps)
        {
            app.IsSelected = true;
        }

        await UpdateAppsAsync(apps);
    }

    private void ToggleUpdatesSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        var updateableApps = GetVisibleUpdateableApps();
        var shouldSelectAll = updateableApps.Any(app => !app.IsSelected);

        foreach (var app in updateableApps)
        {
            app.IsSelected = shouldSelectAll;
        }

        RefreshStats();
    }

    private void OpenStoreButton_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("ms-windows-store://downloadsandupdates") { UseShellExecute = true });
    }

    private void OpenVendorButton_Click(object sender, RoutedEventArgs e)
    {
        if (AppsGrid.SelectedItem is not AppInventoryItem app)
        {
            StatusText.Text = "Select an application first.";
            return;
        }

        var url = app.UpdateUrl ?? VendorUrlFinder.BuildSearchUrl(app);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        AppsView.Refresh();
    }

    private void AppsGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        Dispatcher.BeginInvoke(RefreshStats);
    }

    private async Task RefreshInventoryAsync()
    {
        if (_isBusy)
        {
            return;
        }

        SetBusy(true, "Scanning installed applications...");
        try
        {
            Apps.Clear();
            var items = await _inventoryService.GetInstalledAppsAsync();
            foreach (var app in items.OrderByDescending(app => app.IsUpdateAvailable).ThenBy(app => app.Name))
            {
                app.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(AppInventoryItem.IsSelected))
                    {
                        RefreshStats();
                    }
                };
                Apps.Add(app);
            }

            AppsView.Refresh();
            LastScanText.Text = $"Last scan: {DateTime.Now:g}";
            StatusText.Text = $"Inventory complete. Found {Apps.Count} applications.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Inventory failed.";
            MessageBox.Show(this, ex.Message, "Inventory failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            RefreshStats();
            SetBusy(false);
        }
    }

    private async Task UpdateAppsAsync(IReadOnlyList<AppInventoryItem> apps)
    {
        if (_isBusy)
        {
            return;
        }

        if (apps.Count == 0)
        {
            StatusText.Text = "No updateable applications are selected.";
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"Update {apps.Count} selected application(s)? Some installers may ask for confirmation.",
            "Confirm updates",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        SetBusy(true, "Updating selected applications...");
        var installedAnyUpdate = false;
        try
        {
            foreach (var app in apps)
            {
                StatusText.Text = $"Updating {app.Name}...";
                app.Status = "Updating";
                var result = await _updateService.UpdateAsync(app);
                app.Status = result.StatusText;
                installedAnyUpdate = installedAnyUpdate || result.Installed;

                if (result.NeedsElevation)
                {
                    var elevate = MessageBox.Show(
                        this,
                        $"{app.Name} appears to require administrator permission. Run this update elevated?",
                        "Administrator permission needed",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (elevate == MessageBoxResult.Yes)
                    {
                        _updateService.UpdateElevated(app);
                        app.Status = "Elevated installer launched";
                    }
                }
                else if (result.OpenVendorPage)
                {
                    var open = MessageBox.Show(
                        this,
                        $"{app.Name} cannot be updated automatically. Open the vendor update page?",
                        "Manual update available",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information);

                    if (open == MessageBoxResult.Yes)
                    {
                        Process.Start(new ProcessStartInfo(app.UpdateUrl ?? VendorUrlFinder.BuildSearchUrl(app)) { UseShellExecute = true });
                    }
                }
            }

            StatusText.Text = installedAnyUpdate
                ? "Updates finished. Refreshing inventory..."
                : "Updates finished.";
        }
        finally
        {
            SetBusy(false);
            RefreshStats();
        }

        if (installedAnyUpdate)
        {
            await RefreshInventoryAsync();
        }
    }

    private bool FilterApp(object item)
    {
        if (item is not AppInventoryItem app)
        {
            return false;
        }

        var search = SearchBox?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        return Contains(app.Name, search)
            || Contains(app.Publisher, search)
            || Contains(app.PackageId, search)
            || Contains(app.Source, search)
            || Contains(app.Status, search);
    }

    private static bool Contains(string? value, string search)
    {
        return value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _isBusy = busy;
        ActivityBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.IsEnabled = !busy;
        UpdateSelectedButton.IsEnabled = !busy;
        UpdateAllButton.IsEnabled = !busy;
        OpenStoreButton.IsEnabled = !busy;
        ToggleUpdatesSelectionButton.IsEnabled = !busy;

        if (!string.IsNullOrWhiteSpace(status))
        {
            StatusText.Text = status;
        }
    }

    private void RefreshStats()
    {
        InstalledCountText.Text = Apps.Count.ToString("N0");
        UpdatesCountText.Text = Apps.Count(app => app.IsUpdateAvailable).ToString("N0");
        SelectedCountText.Text = Apps.Count(app => app.IsSelected).ToString("N0");
        var visibleUpdateableApps = GetVisibleUpdateableApps();
        ToggleUpdatesSelectionButton.Content = visibleUpdateableApps.Count > 0
            && visibleUpdateableApps.All(app => app.IsSelected)
            ? "Unselect All Updates"
            : "Select All Updates";
        ToggleUpdatesSelectionButton.IsEnabled = !_isBusy && visibleUpdateableApps.Count > 0;
        UpdateSelectedButton.IsEnabled = !_isBusy;
        UpdateAllButton.IsEnabled = !_isBusy && Apps.Any(app => app.IsUpdateAvailable);
    }

    private List<AppInventoryItem> GetVisibleUpdateableApps()
    {
        return AppsView
            .Cast<AppInventoryItem>()
            .Where(app => app.IsUpdateAvailable)
            .ToList();
    }

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
