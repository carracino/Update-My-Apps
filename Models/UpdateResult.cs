namespace UpdateMyApps.Models;

public sealed record UpdateResult(string StatusText, bool NeedsElevation = false, bool OpenVendorPage = false, bool Installed = false);
