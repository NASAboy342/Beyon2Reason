using Beyon2Reason.Models;

namespace Beyon2Reason.Repositories;

/// <summary>Where designed creatures are kept. Persistence only: no rules about names or genomes here.</summary>
public interface IEvolutionCreatureRepository
{
    /// <summary>Every readable design, newest first. A damaged file is left out.</summary>
    List<EvolutionCreatureDesign> List();

    /// <summary>Null when there is no such creature or its file is not readable.</summary>
    EvolutionCreatureDesign? Read(string id);

    /// <summary>Writes (or replaces) a design. Atomic: a crash never leaves half a file.</summary>
    void Write(EvolutionCreatureDesign design);

    bool Delete(string id);
}
