using System.Net;
using System.Net.Sockets;
using Beyon2Reason.Helper;

namespace Beyon2Reason.Test;

public class PortFinderTests
{
    [Test]
    public void ChooseFreePort_ReturnsThePreferredPort_WhenItIsFree()
    {
        int port = PortFinder.ChooseFreePort(8000, isPortFree: _ => true);

        Assert.That(port, Is.EqualTo(8000));
    }

    [Test]
    public void ChooseFreePort_FallsBackToARandomPort_WhenThePreferredPortIsBusy()
    {
        var randomPorts = new Queue<int>(new[] { 50001, 50002 });

        int port = PortFinder.ChooseFreePort(8000, isPortFree: candidate => candidate == 50002, createRandomPort: () => randomPorts.Dequeue());

        Assert.That(port, Is.EqualTo(50002));
    }

    [Test]
    public void ChooseFreePort_GivesUp_AfterFiveRandomPorts()
    {
        int nextRandomPort = 50000;

        Assert.Throws<InvalidOperationException>(() =>
            PortFinder.ChooseFreePort(8000, isPortFree: _ => false, createRandomPort: () => nextRandomPort++));
    }

    [Test]
    public void PreferredPortFrom_UsesTheEnvironmentValueWhenValid_ElseTheDefault()
    {
        Assert.That(PortFinder.PreferredPortFrom("9123"), Is.EqualTo(9123));
        Assert.That(PortFinder.PreferredPortFrom("80"), Is.EqualTo(PortFinder.DefaultPort));
        Assert.That(PortFinder.PreferredPortFrom("abc"), Is.EqualTo(PortFinder.DefaultPort));
        Assert.That(PortFinder.PreferredPortFrom(null), Is.EqualTo(PortFinder.DefaultPort));
    }

    [Test]
    public void IsPortFree_ReturnsFalse_ForAPortInUse()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int portInUse = ((IPEndPoint)listener.LocalEndpoint).Port;

            Assert.That(PortFinder.IsPortFree(portInUse), Is.False);
        }
        finally
        {
            listener.Stop();
        }
    }
}
