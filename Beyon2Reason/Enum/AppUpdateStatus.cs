namespace Beyon2Reason.Enums;

/// <summary>The outcome of an update check. Sent to the UI as camelCase text ("upToDate", "updateAvailable", ...).</summary>
public enum AppUpdateStatus
{
    UpToDate,
    UpdateAvailable,
    /// <summary>GitHub answered, but nothing has been released yet.</summary>
    NoRelease,
    /// <summary>GitHub could not be reached (no internet, timeout).</summary>
    Unreachable,
    /// <summary>GitHub answered with something that cannot be used.</summary>
    Failed,
}
