# Update My Apps

Update My Apps is a dependency-free Windows 11 desktop application built with .NET WPF. It inventories installed applications, detects available updates through Windows Package Manager, and lets the user update selected apps or all available updates from one modern desktop UI.
Its basically an easy to use GUI to control Winget and update as many Windows apps with a single click.

## Project Layout

- `MainWindow.xaml` defines the WPF interface: sidebar counters, search, update selection controls, application grid, progress indicator, and action buttons.
- `MainWindow.xaml.cs` coordinates UI events, filtering, selection, refresh, update flow, and status text.
- `Models/AppInventoryItem.cs` represents one installed application row in the grid.
- `Models/UpdateResult.cs` represents the result of an attempted update.
- `Services/AppInventoryService.cs` combines registry inventory, winget inventory, and winget update detection into one application list.
- `Services/WingetClient.cs` runs winget commands, parses winget tables, and logs parser details.
- `Services/AppUpdateService.cs` installs updates using winget and detects when elevation or manual fallback is needed.
- `Services/RegistryInventoryReader.cs` reads installed desktop applications from Windows uninstall registry keys.
- `Services/VendorUrlFinder.cs` builds a vendor update search URL when no direct updater is available.
- `Services/AppLogger.cs` writes diagnostic logs under the user's local app data folder.
- `tools/GenerateIcon.ps1` generates the app icon and PNG source sizes.
- `Assets/update-my-apps.ico` is used as the application and window icon.

## Main Window Functions

### Startup

`Window_Loaded` runs when the WPF window opens. It calls `RefreshInventoryAsync`, so the application immediately scans for installed apps and available updates.

### Refresh Inventory

`RefreshButton_Click` calls `RefreshInventoryAsync`.

`RefreshInventoryAsync` does the actual refresh work:

1. Exits early if another operation is already running.
2. Shows the progress bar and disables action buttons through `SetBusy`.
3. Clears the current `Apps` collection.
4. Calls `AppInventoryService.GetInstalledAppsAsync`.
5. Sorts updates to the top, then adds each app to the observable collection.
6. Hooks each row's `PropertyChanged` event so selection count updates immediately.
7. Refreshes the filtered grid view.
8. Updates scan time, status text, and sidebar counters.

If any exception occurs, it shows an error dialog and leaves the UI usable.

### Search

`SearchBox_TextChanged` refreshes `AppsView`, which is the filtered view used by the grid.

`FilterApp` returns visible rows when the search box is empty. When search text exists, it matches against:

- Application name
- Publisher
- Package ID
- Source
- Status

### Select/Unselect All Updates

`ToggleUpdatesSelectionButton_Click` toggles update selection for the currently visible filtered results only.

It calls `GetVisibleUpdateableApps`, which reads from `AppsView` rather than the full `Apps` collection. That means if the user searches for `Microsoft`, the button only selects or unselects visible Microsoft update rows.

The toggle behavior is:

- If any visible update row is unselected, select all visible update rows.
- If all visible update rows are already selected, unselect all visible update rows.

`RefreshStats` updates the button label:

- `Select All Updates` when at least one visible update is unselected.
- `Unselect All Updates` when every visible update is selected.

The button is disabled when no visible update rows exist.

### Update Selected

`UpdateSelectedButton_Click` collects apps where:

- `IsSelected` is true
- `IsUpdateAvailable` is true

It passes those apps to `UpdateAppsAsync`.

### Update All

`UpdateAllButton_Click` selects every app with an available update, then passes that full update list to `UpdateAppsAsync`.

This action ignores the search filter and targets all available updates.

### Update Flow

`UpdateAppsAsync` installs a list of updates:

1. Exits if the app is busy.
2. Shows a message if no updateable apps are selected.
3. Prompts the user to confirm the update count.
4. Runs each update through `AppUpdateService.UpdateAsync`.
5. Updates each row's status as the result is returned.
6. If an update reports that administrator permission is needed, prompts the user and launches an elevated winget command only if approved.
7. If an update cannot be automated, asks whether to open the vendor update page.
8. Tracks whether any update completed successfully.
9. Forces a fresh inventory scan after successful non-elevated installs.

The forced refresh is important because it updates installed/latest versions after winget completes.

### Microsoft Store Updates

`OpenStoreButton_Click` opens:

```text
ms-windows-store://downloadsandupdates
```

This sends the user directly to the Microsoft Store updates page.

### Vendor Page

`OpenVendorButton_Click` opens a vendor URL for the currently selected app row.

It uses:

1. `AppInventoryItem.UpdateUrl` if registry metadata provided one.
2. `VendorUrlFinder.BuildSearchUrl` as a fallback search page.

### Busy State

`SetBusy` controls the progress bar and disables controls while inventory or update work is running.

### Sidebar Counters

`RefreshStats` updates:

- Installed app count
- Available update count
- Selected update count
- Toggle button label and enabled state
- Update button enabled states

## Inventory Logic

### AppInventoryService

`GetInstalledAppsAsync` builds the application list in layers:

1. Reads installed apps from registry through `RegistryInventoryReader`.
2. Checks whether winget is available through `WingetClient.IsAvailableAsync`.
3. If winget is available, merges `winget list` results into the registry list.
4. Reads available updates from `winget upgrade`.
5. Matches updates to existing apps by package ID first, then normalized name.
6. Marks matching apps as updateable.
7. Returns one sorted list for the UI.

`AddOrMerge` prevents duplicate rows by merging registry and winget records where possible.

`Merge` preserves registry metadata such as publisher and vendor URLs while preferring winget package ID/source data for update operations.

`NormalizeName` removes punctuation and normalizes casing so registry and winget names can match more reliably.

## Winget Logic

### Availability

`WingetClient.IsAvailableAsync` runs:

```powershell
winget --version
```

If the exit code is `0` and output is present, winget is treated as available.

### Installed Apps

`ListInstalledAsync` runs:

```powershell
winget list --accept-source-agreements --disable-interactivity
```

The output is parsed into `AppInventoryItem` rows.

### Available Updates

`ListUpdatesAsync` runs:

```powershell
winget upgrade --accept-source-agreements --disable-interactivity
```

The raw winget output is logged, cleaned, parsed, and returned as update rows.

### Installing Updates

`BuildUpgradeArguments` creates commands like:

```powershell
winget upgrade --id "Microsoft.VisualStudioCode" --exact --source "winget" --accept-package-agreements --accept-source-agreements --disable-interactivity
```

`UpgradeAsync` runs that command without elevation first.

`UpdateElevated` reruns the same winget upgrade command with `Verb = "runas"` only after the user confirms elevation.

## Winget Parser

`ParseTable` handles real winget table output.

The parser:

1. Removes ANSI escape sequences.
2. Converts carriage returns to new lines so winget progress spinners do not merge into table headers.
3. Finds a header containing `Name`, `Id`, and `Version`.
4. Confirms that a dashed separator exists after the header.
5. Finds column boundaries from header token positions.
6. Extracts `Name`, `Id`, `Version`, `Available`, and `Source`.
7. Skips summary rows like `11 upgrades available.`
8. Logs each parsed or skipped row.

This is intentionally logged in detail because winget table formatting can vary across versions and terminal environments.

## Registry Logic

`RegistryInventoryReader.ReadInstalledApplications` scans uninstall keys under:

```text
HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall
HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall
HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall
HKEY_CURRENT_USER\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall
```

`ReadApp` extracts:

- Display name
- Display version
- Publisher
- Vendor/update URLs

It skips hidden system components and Windows hotfix/update entries.

## Update Result Logic

`UpdateResult` includes:

- `StatusText`: text shown in the grid row.
- `NeedsElevation`: true when winget output suggests admin permission is required.
- `OpenVendorPage`: true when the app cannot be updated automatically.
- `Installed`: true when winget completed with exit code `0`.

`AppUpdateService.UpdateAsync` uses those fields to tell the UI what to do next.

## Logging

`AppLogger` writes logs to:

```text
%LOCALAPPDATA%\Update My Apps\logs\update-my-apps-YYYYMMDD.log
```

Logs include:

- Winget availability
- Winget command exit codes
- Raw winget upgrade output
- Cleaned output line counts
- Header/separator detection
- Column boundaries
- Parsed rows
- Skipped rows and reasons
- Update command results

## Icon Generation

`tools/GenerateIcon.ps1` uses `System.Drawing` to create a modern updater icon in multiple PNG sizes, then bundles those PNGs into:

```text
Assets\update-my-apps.ico
```

The icon is referenced by:

- `ApplicationIcon` in `UpdateMyApps.csproj`
- `Icon` in `MainWindow.xaml`

## Build and Publish

Build release:

```powershell
dotnet build --configuration Release --no-restore
```

Publish a self-contained single-file executable:

```powershell
dotnet publish --configuration Release --runtime win-x64 --self-contained true --no-restore --output dist
```

The published executable is:

```text
dist\Update My Apps.exe
```

If publish fails with access denied, close any running copy of `Update My Apps.exe` and publish again.

## Metadata

Project metadata is set in `UpdateMyApps.csproj`:

- Assembly name: `Update My Apps`
- Version: `1.3`
- Author: `Jon Carracino`
- Runtime: `win-x64`
- Publish mode: self-contained single-file executable
