using System.Reflection;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

public class ApplicationInformationService : IApplicationInformationService
{
    public ApplicationVersion GetVersion()
    {
        var assembly = typeof(ApplicationInformationService).Assembly;
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                         ?? assembly.GetName().Version?.ToString()
                         ?? "0.0.0";
        return new ApplicationVersion("Beyon2Reason", version);
    }
}
