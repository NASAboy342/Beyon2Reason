using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

public interface IApplicationInformationService
{
    /// <summary>The name and the informational version of the running application.</summary>
    ApplicationVersion GetVersion();
}
