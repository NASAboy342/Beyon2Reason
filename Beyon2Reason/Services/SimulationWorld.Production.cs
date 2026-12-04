using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>Reading what the factories of a team are doing, for the UI (it changes nothing).</summary>
public sealed partial class SimulationWorld
{
    /// <summary>One report per living, finished factory of the team that has something in its queue, in unit-index order.</summary>
    public List<FactoryProductionReport> GetFactoryProductionReports(int team)
    {
        var reports = new List<FactoryProductionReport>();
        foreach (var (factoryIndex, queue) in _productionQueueOfFactory.OrderBy(entry => entry.Key))
        {
            if (_isAlive[factoryIndex] == 0 || _team[factoryIndex] != team || queue.Count == 0 || _buildProgress[factoryIndex] < 1f)
                continue;

            var current = _unitDefinitions[queue.Peek()];
            var factoryDefinition = _unitDefinitions[_unitTypeIndex[factoryIndex]];
            double satisfaction = _satisfactionOfTeam[team];
            double progressPerSecond = factoryDefinition.BuildPower / current.BuildTime * satisfaction;
            float missingProgress = 1f - _productionProgress[factoryIndex];

            var report = new FactoryProductionReport
            {
                UnitIndex = factoryIndex,
                Team = team,
                CurrentUnitTypeIdentifier = current.Identifier,
                Progress = _productionProgress[factoryIndex],
                SecondsLeft = progressPerSecond > 0 ? (float)(missingProgress / progressPerSecond) : null,
                IsWaitingForResources = satisfaction < 0.999,
            };
            foreach (int unitTypeIndex in queue)
            {
                string identifier = _unitDefinitions[unitTypeIndex].Identifier;
                if (report.Queue.Count > 0 && report.Queue[^1].UnitTypeIdentifier == identifier)
                    report.Queue[^1].Count++;
                else
                    report.Queue.Add(new QueuedProduction { UnitTypeIdentifier = identifier, Count = 1 });
            }
            reports.Add(report);
        }
        return reports;
    }
}
