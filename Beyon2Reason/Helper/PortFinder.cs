using System.Net;
using System.Net.Sockets;

namespace Beyon2Reason.Helper;

/// <summary>
/// Chooses the port of the development API: the preferred one (8000, or the BEYON2REASON_PORT setting) if it is free,
/// else up to 5 random free ports, else it gives up.
/// </summary>
public static class PortFinder
{
    public const int DefaultPort = 8000;
    public const int RandomPortAttempts = 5;

    public static int PreferredPortFrom(string? environmentValue) =>
        int.TryParse(environmentValue, out int parsedPort) && parsedPort is >= 1024 and <= 65535
            ? parsedPort
            : DefaultPort;

    public static int ChooseFreePort(int preferredPort, Func<int, bool>? isPortFree = null, Func<int>? createRandomPort = null)
    {
        isPortFree ??= IsPortFree;
        createRandomPort ??= () => Random.Shared.Next(49152, 65536);

        if (isPortFree(preferredPort))
            return preferredPort;

        var portsAlreadyTried = new HashSet<int> { preferredPort };
        while (portsAlreadyTried.Count <= RandomPortAttempts)
        {
            int candidatePort = createRandomPort();
            if (!portsAlreadyTried.Add(candidatePort))
                continue;
            if (isPortFree(candidatePort))
                return candidatePort;
        }

        throw new InvalidOperationException(
            $"No free port: {preferredPort} and {RandomPortAttempts} random ports were all in use. Close the other program or set BEYON2REASON_PORT.");
    }

    public static bool IsPortFree(int port)
    {
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public static string PortFilePath() => Path.Combine(Path.GetTempPath(), "beyon2reason-api-port");

    public static void WritePortFile(string portFilePath, int port) => File.WriteAllText(portFilePath, port.ToString());
}
