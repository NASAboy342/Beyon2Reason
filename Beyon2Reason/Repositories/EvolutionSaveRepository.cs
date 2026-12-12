using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Newtonsoft.Json;

namespace Beyon2Reason.Repositories;

/// <summary>One JSON file per save (id.json) and a small id.meta.json beside it, so listing never reads whole worlds.</summary>
public class EvolutionSaveRepository : IEvolutionSaveRepository
{
    readonly string directoryPath;
    readonly object fileLock = new();

    public EvolutionSaveRepository(string directoryPath) => this.directoryPath = directoryPath;

    string StatePath(string id) => Path.Combine(directoryPath, id + ".json");

    string InfoPath(string id) => Path.Combine(directoryPath, id + ".meta.json");

    public List<EvolutionSaveInfo> List()
    {
        lock (fileLock)
        {
            if (!Directory.Exists(directoryPath))
                return new List<EvolutionSaveInfo>();

            var saves = new List<EvolutionSaveInfo>();
            foreach (string infoPath in Directory.EnumerateFiles(directoryPath, "*.meta.json"))
            {
                try
                {
                    var info = JsonHelper.Deserialize<EvolutionSaveInfo>(File.ReadAllText(infoPath));
                    if (info is not null && File.Exists(StatePath(info.Id)))
                        saves.Add(info);
                }
                catch (JsonException)
                {
                    // A damaged description: that save is left out of the list, the others still show.
                }
            }
            return saves.OrderByDescending(save => save.SavedAtUtc).ToList();
        }
    }

    public EvolutionSaveInfo Write(EvolutionSaveInfo info, EvolutionWorldState state)
    {
        lock (fileLock)
        {
            Directory.CreateDirectory(directoryPath);
            string temporaryPath = StatePath(info.Id) + ".tmp";
            File.WriteAllText(temporaryPath, JsonHelper.Serialize(state));
            info.SizeInBytes = new FileInfo(temporaryPath).Length;
            File.Move(temporaryPath, StatePath(info.Id), overwrite: true);

            string temporaryInfoPath = InfoPath(info.Id) + ".tmp";
            File.WriteAllText(temporaryInfoPath, JsonHelper.Serialize(info));
            File.Move(temporaryInfoPath, InfoPath(info.Id), overwrite: true);
            return info;
        }
    }

    public EvolutionWorldState? Read(string id)
    {
        lock (fileLock)
        {
            if (!File.Exists(StatePath(id)))
                return null;
            try
            {
                return JsonHelper.Deserialize<EvolutionWorldState>(File.ReadAllText(StatePath(id)));
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    public bool Delete(string id)
    {
        lock (fileLock)
        {
            if (!Directory.Exists(directoryPath))
                return false;
            bool existed = File.Exists(StatePath(id)) || File.Exists(InfoPath(id));
            File.Delete(StatePath(id));
            File.Delete(InfoPath(id));
            return existed;
        }
    }
}
