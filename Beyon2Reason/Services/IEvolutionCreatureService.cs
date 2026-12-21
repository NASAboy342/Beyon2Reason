using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>The designer's side of the app: the rules it must show, the starting points, and the library of designed creatures.</summary>
public interface IEvolutionCreatureService
{
    EvolutionDesignCatalog GetCatalog();

    List<EvolutionCreatureTemplate> GetTemplates();

    List<EvolutionCreatureInfo> List();

    /// <exception cref="ArgumentException">Not a valid id, or no readable creature with that id.</exception>
    EvolutionCreatureDesign Get(string id);

    /// <summary>Creates a creature, or replaces the one that has the same name (it keeps its creation time).</summary>
    /// <exception cref="ArgumentException">The name is not 1 to 60 characters with a letter or digit, the note is too long, or the genome breaks a rule (the message says which).</exception>
    EvolutionCreatureDesign Save(EvolutionCreatureRequest? request);

    /// <exception cref="ArgumentException">Not a valid id, or no creature with that id.</exception>
    void Delete(string id);

    /// <summary>Drops the creature into the running world (applied between two ticks; does nothing when the world is full).</summary>
    /// <exception cref="ArgumentException">Not a valid id, no such creature, or the point is outside the world.</exception>
    void Spawn(string id, float? positionX, float? positionY);
}
