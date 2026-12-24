using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

public interface IAppUpdateService
{
    /// <summary>Asks GitHub for the latest release of the app's own repository and compares it with the running version. Never throws for a failed lookup: the answer says so.</summary>
    Task<AppUpdateCheck> CheckForUpdateAsync(CancellationToken cancellationToken);

    /// <summary>Opens a page of the app's own GitHub repository in the system browser.</summary>
    /// <exception cref="ArgumentException">The address is not a page of the app's own repository.</exception>
    /// <exception cref="InvalidOperationException">This build does not know its repository.</exception>
    void OpenRelease(string? url);
}
