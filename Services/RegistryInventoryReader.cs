using Microsoft.Win32;
using UpdateMyApps.Models;

namespace UpdateMyApps.Services;

public sealed class RegistryInventoryReader
{
    private static readonly string[] UninstallPaths =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    ];

    public IReadOnlyList<AppInventoryItem> ReadInstalledApplications()
    {
        var apps = new List<AppInventoryItem>();

        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var path in UninstallPaths)
            {
                using var key = hive.OpenSubKey(path);
                if (key is null)
                {
                    continue;
                }

                foreach (var subkeyName in key.GetSubKeyNames())
                {
                    using var subkey = key.OpenSubKey(subkeyName);
                    var app = ReadApp(subkey);
                    if (app is not null)
                    {
                        apps.Add(app);
                    }
                }
            }
        }

        return apps;
    }

    private static AppInventoryItem? ReadApp(RegistryKey? key)
    {
        if (key is null)
        {
            return null;
        }

        var name = ReadString(key, "DisplayName");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        if (ReadDword(key, "SystemComponent") == 1 || ReadString(key, "ReleaseType") is "Security Update" or "Update Rollup" or "Hotfix")
        {
            return null;
        }

        var updateUrl = FirstNonEmpty(
            ReadString(key, "URLUpdateInfo"),
            ReadString(key, "URLInfoAbout"),
            ReadString(key, "HelpLink"));

        return new AppInventoryItem
        {
            Name = name.Trim(),
            InstalledVersion = ReadString(key, "DisplayVersion") ?? "",
            Publisher = ReadString(key, "Publisher"),
            Source = "Registry",
            UpdateUrl = updateUrl,
            Status = string.IsNullOrWhiteSpace(updateUrl) ? "Installed" : "Vendor page available"
        };
    }

    private static string? ReadString(RegistryKey key, string name)
    {
        return key.GetValue(name) as string;
    }

    private static int? ReadDword(RegistryKey key, string name)
    {
        return key.GetValue(name) is int value ? value : null;
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }
}
