using System.Diagnostics.CodeAnalysis;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Newtonsoft.Json;

namespace Beyon2Reason.Services;

public sealed class UnitDefinitionCatalog : IUnitDefinitionCatalog
{
    private readonly UnitDefinition[] _unitDefinitions;
    private readonly Dictionary<string, int> _indexByIdentifier = new(StringComparer.OrdinalIgnoreCase);

    /// <exception cref="InvalidOperationException">The definitions are invalid; the message lists every problem.</exception>
    public UnitDefinitionCatalog(IReadOnlyList<UnitDefinition> unitDefinitions)
    {
        var problems = UnitDefinitionValidator.FindProblems(unitDefinitions);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException("The unit definitions are invalid:" + Environment.NewLine + "- " + string.Join(Environment.NewLine + "- ", problems));
        }

        _unitDefinitions = unitDefinitions.ToArray();
        for (int unitTypeIndex = 0; unitTypeIndex < _unitDefinitions.Length; unitTypeIndex++)
        {
            _indexByIdentifier.Add(_unitDefinitions[unitTypeIndex].Identifier, unitTypeIndex);
        }
    }

    public static UnitDefinitionCatalog LoadFromFile(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new InvalidOperationException($"The unit definitions file was not found: {filePath}");
        }
        return FromJson(File.ReadAllText(filePath));
    }

    public static UnitDefinitionCatalog FromJson(string json)
    {
        List<UnitDefinition>? unitDefinitions;
        try
        {
            unitDefinitions = JsonHelper.Deserialize<List<UnitDefinition>>(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The unit definitions could not be read: {exception.Message}");
        }
        return new UnitDefinitionCatalog(unitDefinitions ?? new List<UnitDefinition>());
    }

    public int Count => _unitDefinitions.Length;

    public IReadOnlyList<UnitDefinition> UnitDefinitions => _unitDefinitions;

    public UnitDefinition GetByIndex(int unitTypeIndex)
    {
        if (unitTypeIndex < 0 || unitTypeIndex >= _unitDefinitions.Length)
        {
            throw new ArgumentException($"There is no unit type with index {unitTypeIndex}; valid indexes are 0 to {_unitDefinitions.Length - 1}.");
        }
        return _unitDefinitions[unitTypeIndex];
    }

    public UnitDefinition GetByIdentifier(string unitIdentifier) => _unitDefinitions[GetIndexOfIdentifier(unitIdentifier)];

    public bool TryGetByIdentifier(string unitIdentifier, [MaybeNullWhen(false)] out UnitDefinition unitDefinition)
    {
        if (unitIdentifier != null && _indexByIdentifier.TryGetValue(unitIdentifier, out int unitTypeIndex))
        {
            unitDefinition = _unitDefinitions[unitTypeIndex];
            return true;
        }
        unitDefinition = null;
        return false;
    }

    public int GetIndexOfIdentifier(string unitIdentifier)
    {
        if (unitIdentifier == null || !_indexByIdentifier.TryGetValue(unitIdentifier, out int unitTypeIndex))
        {
            throw new ArgumentException($"There is no unit definition with the identifier '{unitIdentifier}'.");
        }
        return unitTypeIndex;
    }
}
