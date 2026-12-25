using Beyon2Reason.Helper;
using Newtonsoft.Json;

namespace Beyon2Reason.Repositories;

public class EvolutionRuleOverridesRepository : IEvolutionRuleOverridesRepository
{
    readonly string filePath;
    readonly object fileLock = new();

    public EvolutionRuleOverridesRepository(string filePath) => this.filePath = filePath;

    public Dictionary<string, double>? Load()
    {
        lock (fileLock)
        {
            if (!File.Exists(filePath))
                return null;
            try
            {
                return JsonHelper.Deserialize<Dictionary<string, double>>(File.ReadAllText(filePath));
            }
            catch (JsonException)
            {
                return null; // damaged or hand-edited into something else: the shipped values are used
            }
        }
    }

    public void Save(Dictionary<string, double> overrides)
    {
        lock (fileLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            string temporaryPath = filePath + ".tmp";
            File.WriteAllText(temporaryPath, JsonHelper.Serialize(overrides));
            File.Move(temporaryPath, filePath, overwrite: true);
        }
    }

    public void Delete()
    {
        lock (fileLock)
            File.Delete(filePath);
    }
}
