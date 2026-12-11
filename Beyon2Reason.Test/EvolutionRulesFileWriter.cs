using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Newtonsoft.Json;

namespace Beyon2Reason.Test;

/// <summary>Writes the default rules as GameData/evolutionRules.json (run it after adding a rule so the shipped file lists every number).</summary>
[Explicit("Regenerates GameData/evolutionRules.json from the defaults")]
public class EvolutionRulesFileWriter
{
    [Test]
    public void WriteDefaultRulesFile()
    {
        string json = JsonConvert.SerializeObject(new EvolutionRules(), Formatting.Indented, JsonHelper.Settings);
        string path = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../Beyon2Reason/GameData/evolutionRules.json"));
        File.WriteAllText(path, json + "\n");
        TestContext.Out.WriteLine(path);
    }
}
