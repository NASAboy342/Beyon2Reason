using System.Diagnostics;

namespace Beyon2Reason.Services;

public class SystemBrowser : IExternalBrowser
{
    public void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
