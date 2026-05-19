using System.Diagnostics;
using UpdateMyApps.Models;

namespace UpdateMyApps.Services;

public sealed class AppUpdateService
{
    private readonly WingetClient _wingetClient = new();

    public async Task<UpdateResult> UpdateAsync(AppInventoryItem app)
    {
        if (!app.CanUseWinget)
        {
            return new UpdateResult("Manual update", OpenVendorPage: true);
        }

        var result = await _wingetClient.UpgradeAsync(app, elevated: false);
        if (result.ExitCode == 0)
        {
            return new UpdateResult("Updated", Installed: true);
        }

        if (LooksLikeElevationRequired(result.Output))
        {
            return new UpdateResult("Needs administrator permission", NeedsElevation: true);
        }

        if (!string.IsNullOrWhiteSpace(app.UpdateUrl))
        {
            return new UpdateResult("Manual update", OpenVendorPage: true);
        }

        return new UpdateResult($"Failed ({result.ExitCode})");
    }

    public void UpdateElevated(AppInventoryItem app)
    {
        if (!app.CanUseWinget)
        {
            Process.Start(new ProcessStartInfo(app.UpdateUrl ?? VendorUrlFinder.BuildSearchUrl(app)) { UseShellExecute = true });
            return;
        }

        var args = WingetClient.BuildUpgradeArguments(app);
        Process.Start(new ProcessStartInfo("winget", args)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Normal
        });
    }

    private static bool LooksLikeElevationRequired(string output)
    {
        return output.Contains("administrator", StringComparison.OrdinalIgnoreCase)
            || output.Contains("elevat", StringComparison.OrdinalIgnoreCase)
            || output.Contains("requires admin", StringComparison.OrdinalIgnoreCase)
            || output.Contains("0x8a150011", StringComparison.OrdinalIgnoreCase);
    }
}
