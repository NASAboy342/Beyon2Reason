namespace Beyon2Reason.Models;

/// <summary>What the UI shows about one team: stock, storage, income and kills. Sent as the "economy" notification.</summary>
public record TeamEconomyReport(
    int Team,
    double Metal,
    double Energy,
    double MetalStorage,
    double EnergyStorage,
    double MetalIncomePerSecond,
    double EnergyIncomePerSecond,
    double EnergyUpkeepPerSecond,
    int Kills);
