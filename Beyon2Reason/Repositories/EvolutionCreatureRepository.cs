using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Newtonsoft.Json;

namespace Beyon2Reason.Repositories;

/// <summary>One JSON file per creature (id.json). A creature is a few kilobytes, so listing simply reads them all.</summary>
public class EvolutionCreatureRepository : IEvolutionCreatureRepository
{
    readonly string directoryPath;
    readonly object fileLock = new();

    public EvolutionCreatureRepository(string directoryPath) => this.directoryPath = directoryPath;

    string DesignPath(string id) => Path.Combine(directoryPath, id + ".json");

    public List<EvolutionCreatureDesign> List()
    {
        lock (fileLock)
        {
            if (!Directory.Exists(directoryPath))
                return new List<EvolutionCreatureDesign>();

            var designs = new List<EvolutionCreatureDesign>();
            foreach (string designPath in Directory.EnumerateFiles(directoryPath, "*.json"))
            {
                EvolutionCreatureDesign? design = TryReadFile(designPath);
                if (design is not null && Path.GetFileNameWithoutExtension(designPath) == design.Id)
                    designs.Add(design);
            }
            return designs.OrderByDescending(design => design.UpdatedAtUtc).ToList();
        }
    }

    public EvolutionCreatureDesign? Read(string id)
    {
        lock (fileLock)
            return File.Exists(DesignPath(id)) ? TryReadFile(DesignPath(id)) : null;
    }

    public void Write(EvolutionCreatureDesign design)
    {
        lock (fileLock)
        {
            Directory.CreateDirectory(directoryPath);
            string temporaryPath = DesignPath(design.Id) + ".tmp";
            File.WriteAllText(temporaryPath, JsonHelper.Serialize(design));
            File.Move(temporaryPath, DesignPath(design.Id), overwrite: true);
        }
    }

    public bool Delete(string id)
    {
        lock (fileLock)
        {
            if (!File.Exists(DesignPath(id)))
                return false;
            File.Delete(DesignPath(id));
            return true;
        }
    }

    static EvolutionCreatureDesign? TryReadFile(string designPath)
    {
        try
        {
            return JsonHelper.Deserialize<EvolutionCreatureDesign>(File.ReadAllText(designPath));
        }
        catch (JsonException)
        {
            return null; // damaged or hand-edited into something else: the other creatures still show
        }
    }
}
