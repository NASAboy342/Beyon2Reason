using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Beyon2Reason.Api;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using Newtonsoft.Json.Linq;
using NSubstitute;

namespace Beyon2Reason.Test;

public class SemanticVersionHelperTests
{
    [TestCase("1.2.0", "1.1.9", true)]
    [TestCase("v1.2.0", "1.1.9", true)]
    [TestCase("V2.0.0", "v1.99.99", true)]
    [TestCase("1.10.0", "1.9.0", true)]   // numbers, not text
    [TestCase("0.1.1", "0.1.0", true)]
    [TestCase("1.2.0", "1.2.0", false)]
    [TestCase("v1.2.0", "1.2.0", false)]
    [TestCase("1.1.0", "1.2.0", false)]
    [TestCase("1.2.0-beta1", "1.2.0", false)]   // the suffix is ignored
    [TestCase("1.3.0-beta1", "1.2.0+build5", true)]
    [TestCase("1.2.0+abc123", "1.2.0", false)]
    public void ComparesByTheNumbers(string latest, string current, bool expectedNewer) =>
        Assert.That(SemanticVersionHelper.IsNewer(latest, current), Is.EqualTo(expectedNewer));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("latest")]
    [TestCase("v")]
    public void AnUnreadableLatestIsNeverNewer(string? latest) =>
        Assert.That(SemanticVersionHelper.IsNewer(latest, "1.0.0"), Is.False);

    [Test]
    public void AnUnreadableCurrentVersionIsOlderThanAnything() =>
        Assert.That(SemanticVersionHelper.IsNewer("0.0.1", "dev"), Is.True);

    [Test]
    public void DisplayDropsTheV() => Assert.That(SemanticVersionHelper.Display(" v1.4.0 "), Is.EqualTo("1.4.0"));
}

/// <summary>Answers every request with what the test says, and remembers what was asked.</summary>
public class FakeGitHubHandler : HttpMessageHandler
{
    public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
    public List<string> RequestedAddresses { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestedAddresses.Add(request.RequestUri!.ToString());
        return Task.FromResult(Respond(request));
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

public class AppUpdateServiceTests
{
    const string Repository = "someone/the-app";
    FakeGitHubHandler handler = null!;
    IExternalBrowser browser = null!;
    IApplicationInformationService information = null!;

    const string ReleaseJson = """
        {"tag_name":"v0.3.0","html_url":"https://github.com/someone/the-app/releases/tag/v0.3.0","published_at":"2026-12-20T10:00:00Z",
         "assets":[{"name":"The-App-0.3.0-osx-arm64.dmg","browser_download_url":"https://github.com/someone/the-app/releases/download/v0.3.0/The-App-0.3.0-osx-arm64.dmg"},
                   {"name":"The-App-0.3.0-win-x64-setup.exe","browser_download_url":"https://github.com/someone/the-app/releases/download/v0.3.0/The-App-0.3.0-win-x64-setup.exe"}]}
        """;

    [SetUp]
    public void SetUp()
    {
        handler = new FakeGitHubHandler();
        browser = Substitute.For<IExternalBrowser>();
        information = Substitute.For<IApplicationInformationService>();
        information.GetVersion().Returns(new ApplicationVersion("The App", "0.2.0"));
    }

    AppUpdateService Create(string? repository = Repository, DownloadPlatform platform = DownloadPlatform.MacOs) =>
        new(new HttpClient(handler), information, browser, repository, platform);

    [Test]
    public async Task ANewerReleaseIsAnUpdateWithItsPageAndTheFileForThisComputer()
    {
        handler.Respond = _ => FakeGitHubHandler.Json(ReleaseJson);
        var check = await Create().CheckForUpdateAsync(CancellationToken.None);

        Assert.That(check.Status, Is.EqualTo(AppUpdateStatus.UpdateAvailable));
        Assert.That((check.CurrentVersion, check.LatestVersion), Is.EqualTo(("0.2.0", "0.3.0")));
        Assert.That(check.ReleaseUrl, Is.EqualTo("https://github.com/someone/the-app/releases/tag/v0.3.0"));
        Assert.That(check.DownloadUrl, Does.EndWith("The-App-0.3.0-osx-arm64.dmg"));
        Assert.That(check.PublishedAtUtc, Is.EqualTo(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)));
        Assert.That(check.Message, Does.Contain("0.3.0"));
        Assert.That(handler.RequestedAddresses, Is.EqualTo(new[] { "https://api.github.com/repos/someone/the-app/releases/latest" }));
    }

    [TestCase(DownloadPlatform.MacOs, ".dmg")]
    [TestCase(DownloadPlatform.Windows, "-setup.exe")]
    public async Task TheDownloadIsTheFileOfThisPlatform(DownloadPlatform platform, string expectedEnd)
    {
        handler.Respond = _ => FakeGitHubHandler.Json(ReleaseJson);
        var check = await Create(platform: platform).CheckForUpdateAsync(CancellationToken.None);
        Assert.That(check.DownloadUrl, Does.EndWith(expectedEnd));
    }

    [Test]
    public async Task OnAnotherSystemThereIsNoDirectDownloadButStillThePage()
    {
        handler.Respond = _ => FakeGitHubHandler.Json(ReleaseJson);
        var check = await Create(platform: DownloadPlatform.Other).CheckForUpdateAsync(CancellationToken.None);
        Assert.That(check.DownloadUrl, Is.Null);
        Assert.That(check.ReleaseUrl, Is.Not.Null);
    }

    [Test]
    public async Task AReleaseWithoutTheRightFileHasNoDownload()
    {
        handler.Respond = _ => FakeGitHubHandler.Json("""{"tag_name":"v0.3.0","html_url":"https://github.com/someone/the-app/releases/tag/v0.3.0","assets":[]}""");
        var check = await Create().CheckForUpdateAsync(CancellationToken.None);
        Assert.That(check.Status, Is.EqualTo(AppUpdateStatus.UpdateAvailable));
        Assert.That(check.DownloadUrl, Is.Null);
    }

    [TestCase("v0.2.0", "You have the latest version.")]
    [TestCase("0.2.0", "You have the latest version.")]
    [TestCase("v0.1.0", "You have the latest version.")] // the latest release is older than this build: nothing to do
    [TestCase("v0.2.0-beta1", "You have the latest version.")]
    public async Task AnEqualOrOlderReleaseIsUpToDate(string tag, string expectedMessage)
    {
        handler.Respond = _ => FakeGitHubHandler.Json($$"""{"tag_name":"{{tag}}","html_url":"https://github.com/someone/the-app/releases/tag/{{tag}}","assets":[]}""");
        var check = await Create().CheckForUpdateAsync(CancellationToken.None);
        Assert.That(check.Status, Is.EqualTo(AppUpdateStatus.UpToDate));
        Assert.That(check.Message, Is.EqualTo(expectedMessage));
    }

    [Test]
    public async Task TheRunningVersionIsShownWithoutAV()
    {
        information.GetVersion().Returns(new ApplicationVersion("The App", "v0.2.0"));
        handler.Respond = _ => FakeGitHubHandler.Json(ReleaseJson);
        Assert.That((await Create().CheckForUpdateAsync(CancellationToken.None)).CurrentVersion, Is.EqualTo("0.2.0"));
    }

    [Test]
    public async Task NoReleaseYetIsNotAnError()
    {
        handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        var check = await Create().CheckForUpdateAsync(CancellationToken.None);
        Assert.That(check.Status, Is.EqualTo(AppUpdateStatus.NoRelease));
        Assert.That(check.LatestVersion, Is.Null);
    }

    [TestCase(HttpStatusCode.Forbidden)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task AnyOtherHttpErrorIsAFailedCheckThatNamesTheCode(HttpStatusCode status)
    {
        handler.Respond = _ => new HttpResponseMessage(status);
        var check = await Create().CheckForUpdateAsync(CancellationToken.None);
        Assert.That(check.Status, Is.EqualTo(AppUpdateStatus.Failed));
        Assert.That(check.Message, Does.Contain(((int)status).ToString()));
    }

    [Test]
    public async Task NoConnectionIsUnreachable()
    {
        handler.Respond = _ => throw new HttpRequestException("no route to host");
        Assert.That((await Create().CheckForUpdateAsync(CancellationToken.None)).Status, Is.EqualTo(AppUpdateStatus.Unreachable));
    }

    [Test]
    public async Task ATimeoutIsUnreachable()
    {
        handler.Respond = _ => throw new TaskCanceledException("the request timed out");
        Assert.That((await Create().CheckForUpdateAsync(CancellationToken.None)).Status, Is.EqualTo(AppUpdateStatus.Unreachable));
    }

    [TestCase("this is not json")]
    [TestCase("{}")]
    [TestCase("""{"tag_name":"","html_url":"x"}""")]
    [TestCase("""{"tag_name":"nightly","html_url":"x"}""")]
    [TestCase("null")]
    public async Task AnAnswerThatCannotBeUsedIsAFailedCheck(string body)
    {
        handler.Respond = _ => FakeGitHubHandler.Json(body);
        var check = await Create().CheckForUpdateAsync(CancellationToken.None);
        Assert.That(check.Status, Is.EqualTo(AppUpdateStatus.Failed));
        Assert.That(check.Message, Is.Not.Empty);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task ABuildThatDoesNotKnowItsRepositoryNeverAsksAnybody(string? repository)
    {
        var check = await Create(repository).CheckForUpdateAsync(CancellationToken.None);
        Assert.That(check.Status, Is.EqualTo(AppUpdateStatus.Failed));
        Assert.That(handler.RequestedAddresses, Is.Empty);
        Assert.Throws<InvalidOperationException>(() => Create(repository).OpenRelease("https://github.com/someone/the-app"));
    }

    [Test]
    public void TheBuildKnowsItsRepositoryFromTheCsproj() =>
        Assert.That(AppUpdateService.ReadRepositoryFromAssembly(), Does.Match(@"^[\w.-]+/[\w.-]+$"));

    // ---------------------------------------------------------------- opening a page

    [TestCase("https://github.com/someone/the-app")]
    [TestCase("https://github.com/someone/the-app/")]
    [TestCase("https://github.com/someone/the-app/releases/latest")]
    [TestCase("https://github.com/someone/the-app/releases/tag/v0.3.0")]
    [TestCase("https://github.com/Someone/The-App/releases")]   // GitHub does not care about case
    [TestCase("  https://github.com/someone/the-app/releases  ")]
    public void OwnRepositoryPagesOpenInTheBrowser(string url)
    {
        Create().OpenRelease(url);
        browser.Received(1).Open(Arg.Is<string>(opened => opened.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) && opened.Contains("the-app", StringComparison.OrdinalIgnoreCase)));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not a url")]
    [TestCase("http://github.com/someone/the-app")]                              // not https
    [TestCase("https://github.com.evil.com/someone/the-app")]                    // another host that starts like it
    [TestCase("https://evil.com/github.com/someone/the-app")]
    [TestCase("https://github.com@evil.com/someone/the-app")]                    // credentials trick
    [TestCase("https://someone:secret@github.com/someone/the-app")]
    [TestCase("https://github.com:8443/someone/the-app")]
    [TestCase("https://github.com/someone/other-app/releases")]                  // another repository
    [TestCase("https://github.com/someone/the-app-evil/releases")]               // shares only the start of the name
    [TestCase("https://github.com/someone")]
    [TestCase("https://github.com/")]
    [TestCase("https://github.com/someone/the-app/../other-app/releases")]       // dots are resolved first
    [TestCase("https://github.com/someone/the-app/%2e%2e/other-app")]
    [TestCase("https://github.com/someone/the-app\\..\\..\\x")]
    [TestCase("file:///etc/passwd")]
    [TestCase("javascript:alert(1)")]
    [TestCase("ftp://github.com/someone/the-app")]
    public void AnythingElseIsRefusedAndNothingIsOpened(string? url)
    {
        Assert.Throws<ArgumentException>(() => Create().OpenRelease(url));
        browser.DidNotReceiveWithAnyArgs().Open(default!);
    }

    [TearDown]
    public void TearDown() => handler.Dispose();
}

public class AppUpdateEndpointsTests
{
    WebApplication webApplication = null!;
    HttpClient client = null!;
    FakeGitHubHandler handler = null!;
    IExternalBrowser browser = null!;

    [SetUp]
    public async Task SetUp()
    {
        handler = new FakeGitHubHandler();
        browser = Substitute.For<IExternalBrowser>();
        var information = Substitute.For<IApplicationInformationService>();
        information.GetVersion().Returns(new ApplicationVersion("The App", "0.2.0"));
        var updateService = new AppUpdateService(new HttpClient(handler), information, browser, "someone/the-app", DownloadPlatform.MacOs);

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        webApplication = builder.Build();
        webApplication.MapApplicationEndpoints(information, updateService);
        await webApplication.StartAsync();
        client = new HttpClient { BaseAddress = new Uri(webApplication.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()) };
    }

    [TearDown]
    public async Task TearDown()
    {
        client.Dispose();
        handler.Dispose();
        await webApplication.StopAsync();
        await webApplication.DisposeAsync();
    }

    static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    [Test]
    public async Task TheUpdateRouteAnswersWithCamelCaseFieldsAndATextStatus()
    {
        handler.Respond = _ => FakeGitHubHandler.Json("""{"tag_name":"v0.3.0","html_url":"https://github.com/someone/the-app/releases/tag/v0.3.0","published_at":"2026-12-20T10:00:00Z","assets":[{"name":"x.dmg","browser_download_url":"https://github.com/someone/the-app/releases/download/v0.3.0/x.dmg"}]}""");
        var response = await client.GetAsync("/api/app/update");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body["status"]!.Value<string>(), Is.EqualTo("updateAvailable"));
        Assert.That(body["currentVersion"]!.Value<string>(), Is.EqualTo("0.2.0"));
        Assert.That(body["latestVersion"]!.Value<string>(), Is.EqualTo("0.3.0"));
        Assert.That(body["releaseUrl"]!.Value<string>(), Does.Contain("releases/tag/v0.3.0"));
        Assert.That(body["downloadUrl"]!.Value<string>(), Does.EndWith("x.dmg"));
        Assert.That(body["publishedAtUtc"], Is.Not.Null);
    }

    [TestCase(HttpStatusCode.NotFound, "noRelease")]
    [TestCase(HttpStatusCode.Forbidden, "failed")]
    public async Task AFailedLookupIsStill200WithAStatusAndAMessage(HttpStatusCode githubStatus, string expectedStatus)
    {
        handler.Respond = _ => new HttpResponseMessage(githubStatus);
        var response = await client.GetAsync("/api/app/update");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body["status"]!.Value<string>(), Is.EqualTo(expectedStatus));
        Assert.That(body["message"]!.Value<string>(), Is.Not.Empty);
        Assert.That(body["latestVersion"], Is.Null); // null fields are left out
    }

    [Test]
    public async Task NoInternetIsUnreachableOverHttpToo()
    {
        handler.Respond = _ => throw new HttpRequestException("offline");
        var body = JObject.Parse(await client.GetStringAsync("/api/app/update"));
        Assert.That(body["status"]!.Value<string>(), Is.EqualTo("unreachable"));
    }

    [Test]
    public async Task TheVersionRouteStillWorks()
    {
        var body = JObject.Parse(await client.GetStringAsync("/api/app/version"));
        Assert.That((body["name"]!.Value<string>(), body["version"]!.Value<string>()), Is.EqualTo(("The App", "0.2.0")));
    }

    [Test]
    public async Task OpeningAnOwnPageWorks()
    {
        var response = await client.PostAsync("/api/app/open-release", Json("""{"url":"https://github.com/someone/the-app/releases/tag/v0.3.0"}"""));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(JObject.Parse(await response.Content.ReadAsStringAsync())["opened"]!.Value<string>(), Does.Contain("releases/tag/v0.3.0"));
        browser.Received(1).Open("https://github.com/someone/the-app/releases/tag/v0.3.0");
    }

    [TestCase("""{"url":"https://evil.com/x"}""")]
    [TestCase("""{"url":"https://github.com.evil.com/someone/the-app"}""")]
    [TestCase("""{"url":""}""")]
    [TestCase("{}")]
    [TestCase("null")]
    public async Task AnythingElseIs400WithAMessageAndOpensNothing(string body)
    {
        var response = await client.PostAsync("/api/app/open-release", Json(body));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(JObject.Parse(await response.Content.ReadAsStringAsync())["error"]!.Value<string>(), Does.Contain("own GitHub repository"));
        browser.DidNotReceiveWithAnyArgs().Open(default!);
    }
}
