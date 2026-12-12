using System.Text.RegularExpressions;
using Beyon2Reason.Models;
using Beyon2Reason.Repositories;

namespace Beyon2Reason.Services;

/// <summary>The rules of saving: how a name becomes a file name, what a save says about itself, and that a world is only replaced by a whole one.</summary>
public partial class EvolutionSaveService : IEvolutionSaveService
{
    const int MaximumNameLength = 60;
    static readonly TimeSpan ActionTimeout = TimeSpan.FromSeconds(20);

    readonly IEvolutionService evolutionService;
    readonly IEvolutionSaveRepository repository;

    public EvolutionSaveService(IEvolutionService evolutionService, IEvolutionSaveRepository repository)
    {
        this.evolutionService = evolutionService;
        this.repository = repository;
    }

    public List<EvolutionSaveInfo> List() => repository.List();

    public async Task<EvolutionSaveInfo> SaveAsync(string? name)
    {
        string cleanName = (name ?? "").Trim();
        if (cleanName.Length == 0 || cleanName.Length > MaximumNameLength)
            throw new ArgumentException($"The name must be 1 to {MaximumNameLength} characters.");
        string id = IdFromName(cleanName);
        if (id.Length == 0)
            throw new ArgumentException("The name needs at least one letter or digit.");

        EvolutionWorldState state = await evolutionService.CaptureStateAsync().WaitAsync(ActionTimeout);
        var info = new EvolutionSaveInfo
        {
            Id = id,
            Name = cleanName,
            SavedAtUtc = DateTime.UtcNow,
            Seconds = state.Seconds,
            Organisms = state.Organisms.Count,
            Species = state.Organisms.Select(organism => organism.SpeciesId).Distinct().Count(),
            Dots = state.Dots.Count,
            MaximumGeneration = state.Organisms.Count == 0 ? 0 : state.Organisms.Max(organism => organism.Generation),
        };
        return repository.Write(info, state);
    }

    public async Task LoadAsync(string id)
    {
        RequireValidId(id);
        EvolutionWorldState state = repository.Read(id) ?? throw new ArgumentException($"There is no readable save '{id}'.");
        await evolutionService.RestoreStateAsync(state).WaitAsync(ActionTimeout);
    }

    public void Delete(string id)
    {
        RequireValidId(id);
        if (!repository.Delete(id))
            throw new ArgumentException($"There is no save '{id}'.");
    }

    /// <summary>Lower-case letters, digits, "-" and "_"; everything else becomes one "-". Never contains a path separator or a dot.</summary>
    public static string IdFromName(string name) => NotAllowed().Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');

    static void RequireValidId(string id)
    {
        if (!ValidId().IsMatch(id ?? ""))
            throw new ArgumentException("That is not a save id.");
    }

    [GeneratedRegex("[^a-z0-9_]+")]
    private static partial Regex NotAllowed();

    [GeneratedRegex("^[a-z0-9_][a-z0-9_-]{0,59}$")]
    private static partial Regex ValidId();
}
