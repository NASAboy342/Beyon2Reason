using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

public interface IEvolutionSaveService
{
    List<EvolutionSaveInfo> List();

    /// <summary>Saves the running world under a name (the same name replaces the earlier save).</summary>
    /// <exception cref="ArgumentException">The name is empty, too long or has no letters or digits.</exception>
    Task<EvolutionSaveInfo> SaveAsync(string? name);

    /// <summary>Continues a saved world: it replaces the running one.</summary>
    /// <exception cref="ArgumentException">There is no such save.</exception>
    /// <exception cref="InvalidOperationException">The save is damaged or does not fit this world.</exception>
    Task LoadAsync(string id);

    /// <exception cref="ArgumentException">There is no such save.</exception>
    void Delete(string id);
}
