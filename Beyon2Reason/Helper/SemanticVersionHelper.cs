namespace Beyon2Reason.Helper;

/// <summary>Compares version texts like "v1.2.0", "1.2.0-beta1" or "1.2.0+build5" by their number part only.</summary>
public static class SemanticVersionHelper
{
    /// <summary>Reads the numbers of a version text; a leading "v" and anything after "-" or "+" are ignored.</summary>
    public static bool TryParse(string? text, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string core = text.Trim().TrimStart('v', 'V').Split('-', '+')[0];
        if (!Version.TryParse(core, out Version? parsed))
            return false;
        version = parsed;
        return true;
    }

    /// <summary>True when <paramref name="latest"/> is a higher version than <paramref name="current"/>. An unreadable latest is never newer; an unreadable current is older than anything readable.</summary>
    public static bool IsNewer(string? latest, string? current)
    {
        if (!TryParse(latest, out Version latestVersion))
            return false;
        if (!TryParse(current, out Version currentVersion))
            return true;
        return latestVersion.CompareTo(currentVersion) > 0;
    }

    /// <summary>The version text without a leading "v" (what the user reads).</summary>
    public static string Display(string text) => text.Trim().TrimStart('v', 'V');
}
