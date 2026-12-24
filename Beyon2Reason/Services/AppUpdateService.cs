using System.Reflection;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Newtonsoft.Json;

namespace Beyon2Reason.Services;

public class AppUpdateService : IAppUpdateService
{
    public const string RepositoryMetadataKey = "GitHubRepository";

    readonly HttpClient httpClient;
    readonly IApplicationInformationService applicationInformation;
    readonly IExternalBrowser externalBrowser;
    readonly string? repository;
    readonly DownloadPlatform platform;

    /// <param name="repository">"owner/repo" of the app's own GitHub repository, or null when the build does not know it.</param>
    public AppUpdateService(HttpClient httpClient, IApplicationInformationService applicationInformation, IExternalBrowser externalBrowser, string? repository, DownloadPlatform platform)
    {
        this.httpClient = httpClient;
        this.applicationInformation = applicationInformation;
        this.externalBrowser = externalBrowser;
        this.repository = string.IsNullOrWhiteSpace(repository) ? null : repository.Trim().Trim('/');
        this.platform = platform;
    }

    /// <summary>The repository the build was made for, from the assembly metadata declared in the csproj.</summary>
    public static string? ReadRepositoryFromAssembly() =>
        typeof(AppUpdateService).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(attribute => attribute.Key == RepositoryMetadataKey)?.Value;

    public static DownloadPlatform DetectPlatform() =>
        OperatingSystem.IsMacOS() ? DownloadPlatform.MacOs : OperatingSystem.IsWindows() ? DownloadPlatform.Windows : DownloadPlatform.Other;

    public async Task<AppUpdateCheck> CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        string currentVersion = SemanticVersionHelper.Display(applicationInformation.GetVersion().Version);
        if (repository is null)
            return Answer(currentVersion, AppUpdateStatus.Failed, "This build does not know where its releases are published.");

        try
        {
            using HttpResponseMessage response = await httpClient.GetAsync($"https://api.github.com/repos/{repository}/releases/latest", cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return Answer(currentVersion, AppUpdateStatus.NoRelease, "No version has been released yet.");
            if (!response.IsSuccessStatusCode)
                return Answer(currentVersion, AppUpdateStatus.Failed, $"GitHub answered {(int)response.StatusCode}. Try again later.");

            GitHubRelease? release = JsonConvert.DeserializeObject<GitHubRelease>(await response.Content.ReadAsStringAsync(cancellationToken));
            if (release is null || string.IsNullOrWhiteSpace(release.TagName) || !SemanticVersionHelper.TryParse(release.TagName, out _))
                return Answer(currentVersion, AppUpdateStatus.Failed, "The latest release could not be read.");

            string latestVersion = SemanticVersionHelper.Display(release.TagName);
            bool isNewer = SemanticVersionHelper.IsNewer(latestVersion, currentVersion);
            AppUpdateCheck check = Answer(currentVersion, isNewer ? AppUpdateStatus.UpdateAvailable : AppUpdateStatus.UpToDate,
                isNewer ? $"Version {latestVersion} is available." : "You have the latest version.");
            check.LatestVersion = latestVersion;
            check.ReleaseUrl = release.HtmlUrl;
            check.PublishedAtUtc = release.PublishedAt?.ToUniversalTime();
            check.DownloadUrl = FindDownloadFor(release);
            return check;
        }
        catch (JsonException)
        {
            return Answer(currentVersion, AppUpdateStatus.Failed, "The latest release could not be read.");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return Answer(currentVersion, AppUpdateStatus.Unreachable, "GitHub could not be reached. Check your internet connection.");
        }
    }

    public void OpenRelease(string? url)
    {
        if (repository is null)
            throw new InvalidOperationException("This build does not know where its releases are published.");
        if (!IsPageOfOwnRepository(url, repository, out string address))
            throw new ArgumentException("Only pages of the app's own GitHub repository can be opened.");
        externalBrowser.Open(address);
    }

    /// <summary>https only, host exactly github.com, no credentials or odd port, and the path inside "/owner/repo" (dots in the path are resolved first, so "/owner/repo/../other" is refused).</summary>
    public static bool IsPageOfOwnRepository(string? url, string repository, out string address)
    {
        address = "";
        if (string.IsNullOrWhiteSpace(url) || url.Contains('\\') || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri))
            return false;
        bool isPlainGitHub = uri.Scheme == Uri.UriSchemeHttps && uri.Host == "github.com" && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo);
        if (!isPlainGitHub)
            return false;
        string root = "/" + repository.Trim('/');
        string path = uri.AbsolutePath;
        bool insideRepository = path.Equals(root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);
        if (!insideRepository)
            return false;
        address = uri.AbsoluteUri;
        return true;
    }

    string? FindDownloadFor(GitHubRelease release)
    {
        string? suffix = platform switch
        {
            DownloadPlatform.MacOs => ".dmg",
            DownloadPlatform.Windows => "-setup.exe",
            _ => null,
        };
        if (suffix is null)
            return null;
        return release.Assets?.FirstOrDefault(asset => asset.Name?.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) == true)?.BrowserDownloadUrl;
    }

    static AppUpdateCheck Answer(string currentVersion, AppUpdateStatus status, string message) =>
        new() { CurrentVersion = currentVersion, Status = status, Message = message };
}
