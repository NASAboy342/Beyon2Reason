using Beyon2Reason.Enums;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace Beyon2Reason.Models;

/// <summary>The answer to "is there a newer version?". A failed lookup is an answer too (status + message), not an error.</summary>
public class AppUpdateCheck
{
    public string CurrentVersion { get; set; } = "";
    public string? LatestVersion { get; set; }
    [JsonConverter(typeof(StringEnumConverter), typeof(CamelCaseNamingStrategy))]
    public AppUpdateStatus Status { get; set; }
    /// <summary>The release page of the latest version on GitHub.</summary>
    public string? ReleaseUrl { get; set; }
    /// <summary>The file of the latest release made for this computer (.dmg on macOS, the setup .exe on Windows), when it has one.</summary>
    public string? DownloadUrl { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public string Message { get; set; } = "";
}

public class OpenReleaseRequest
{
    public string? Url { get; set; }
}

/// <summary>The part of GitHub's "latest release" answer that is used (names as GitHub writes them).</summary>
public class GitHubRelease
{
    [JsonProperty("tag_name")] public string? TagName { get; set; }
    [JsonProperty("html_url")] public string? HtmlUrl { get; set; }
    [JsonProperty("published_at")] public DateTime? PublishedAt { get; set; }
    [JsonProperty("assets")] public List<GitHubReleaseAsset>? Assets { get; set; }
}

public class GitHubReleaseAsset
{
    [JsonProperty("name")] public string? Name { get; set; }
    [JsonProperty("browser_download_url")] public string? BrowserDownloadUrl { get; set; }
}
