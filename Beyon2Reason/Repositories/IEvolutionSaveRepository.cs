using Beyon2Reason.Models;

namespace Beyon2Reason.Repositories;

/// <summary>Where saved evolution worlds are kept. Persistence only: no rules about names or worlds here.</summary>
public interface IEvolutionSaveRepository
{
    List<EvolutionSaveInfo> List();

    /// <summary>Writes (or replaces) a save. Atomic: a crash never leaves half a world.</summary>
    EvolutionSaveInfo Write(EvolutionSaveInfo info, EvolutionWorldState state);

    /// <summary>Null when there is no such save or its file is not readable as a world.</summary>
    EvolutionWorldState? Read(string id);

    bool Delete(string id);
}
