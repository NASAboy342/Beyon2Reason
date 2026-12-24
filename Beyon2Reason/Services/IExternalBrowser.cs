namespace Beyon2Reason.Services;

/// <summary>Opens an address in the computer's own web browser (the app's window cannot be trusted to open external links).</summary>
public interface IExternalBrowser
{
    void Open(string url);
}
