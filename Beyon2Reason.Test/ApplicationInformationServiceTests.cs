using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class ApplicationInformationServiceTests
{
    [Test]
    public void GetVersion_ReturnsTheNameAndANonEmptyVersion()
    {
        IApplicationInformationService service = new ApplicationInformationService();

        var version = service.GetVersion();

        Assert.That(version.Name, Is.EqualTo("Beyon2Reason"));
        Assert.That(version.Version, Is.Not.Empty);
    }
}
