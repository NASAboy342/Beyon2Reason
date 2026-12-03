using System.Diagnostics.CodeAnalysis;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// All unit and building types, loaded and validated once. Every type has a stable numeric index (its position in the file)
/// so the simulation can store a small number per unit instead of a text.
/// </summary>
public interface IUnitDefinitionCatalog
{
    int Count { get; }

    IReadOnlyList<UnitDefinition> UnitDefinitions { get; }

    /// <summary>Throws ArgumentException when the index is outside 0 to Count - 1.</summary>
    UnitDefinition GetByIndex(int unitTypeIndex);

    /// <summary>Throws ArgumentException when no unit definition has this identifier (letter case is ignored).</summary>
    UnitDefinition GetByIdentifier(string unitIdentifier);

    bool TryGetByIdentifier(string unitIdentifier, [MaybeNullWhen(false)] out UnitDefinition unitDefinition);

    /// <summary>Throws ArgumentException when no unit definition has this identifier.</summary>
    int GetIndexOfIdentifier(string unitIdentifier);
}
