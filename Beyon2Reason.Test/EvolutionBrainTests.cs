using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class EvolutionBrainTests
{
    static readonly EvolutionRules Rules = new();

    static EvolutionGenome BrainBody() => EvolutionTestWorld.Genome(
        (EvolutionDotType.Brain, 0, 0), (EvolutionDotType.Motion, 0, 1), (EvolutionDotType.Radar, 0, 2), (EvolutionDotType.Motor, 0, 3));

    [Test]
    public void ChannelCountsFollowTheDotTypes()
    {
        var brain = new EvolutionBrain(BrainBody(), Rules);
        Assert.That(brain.InputCount, Is.EqualTo(2 + Rules.RadarSectorCount * 4), "core: bias and energy; radar: sectors × classes");
        Assert.That(brain.OutputCount, Is.EqualTo(3), "motion: two, motor: one");
    }

    [Test]
    public void ADirectConnectionPassesTheInputThroughTanh()
    {
        var genome = BrainBody();
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(0, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(2, 0), Weight = 0.5f });
        var brain = new EvolutionBrain(genome, Rules);
        brain.SetInput(brain.InputIndexOf(0, 0), 1);
        brain.Think();
        Assert.That(brain.GetActivation(brain.OutputIndexOf(2, 0)), Is.EqualTo(MathF.Tanh(0.5f)).Within(1e-6));
        Assert.That(brain.GetActivation(brain.OutputIndexOf(2, 1)), Is.EqualTo(0));
    }

    [Test]
    public void AHiddenNeuronPassesTheSignalOn()
    {
        var genome = BrainBody();
        genome.HiddenNeuronCount = 1;
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(0, 0), TargetId = 0, Weight = 2 });
        genome.Connections.Add(new EvolutionConnectionGene { SourceIsHidden = true, SourceId = 0, TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(2, 0), Weight = 1 });
        var brain = new EvolutionBrain(genome, Rules);
        brain.SetInput(brain.InputIndexOf(0, 0), 1);
        brain.Think();
        Assert.That(brain.HiddenCount, Is.EqualTo(1));
        Assert.That(brain.GetActivation(brain.OutputIndexOf(2, 0)), Is.EqualTo(MathF.Tanh(MathF.Tanh(2))).Within(1e-6));
    }

    [Test]
    public void ConnectionsToDotsTheBodyDoesNotHaveAreIgnored()
    {
        var genome = BrainBody();
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(9, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(2, 0), Weight = 1 });
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(0, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(2, 5), Weight = 1 });
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(1, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(2, 0), Weight = 1 });
        var brain = new EvolutionBrain(genome, Rules);
        Assert.That(brain.ConnectionCount, Is.EqualTo(0), "node 1 has no inputs, node 9 does not exist, channel 5 of a motion dot does not exist");
    }

    [Test]
    public void HiddenNeuronsAreCappedByTheBrainDotsTheBodyHas()
    {
        var oneBrain = BrainBody();
        oneBrain.HiddenNeuronCount = 100;
        Assert.That(new EvolutionBrain(oneBrain, Rules).HiddenCount, Is.EqualTo(Rules.HiddenNeuronsPerBrainDot));

        var noBrain = EvolutionTestWorld.Genome((EvolutionDotType.Motion, 0, 0));
        noBrain.HiddenNeuronCount = 5;
        Assert.That(new EvolutionBrain(noBrain, Rules).HiddenCount, Is.EqualTo(0), "no brain dot, no neurons");
    }

    [Test]
    public void AHiddenNeuronCannotListenToALaterOne()
    {
        var genome = BrainBody();
        genome.HiddenNeuronCount = 2;
        genome.Connections.Add(new EvolutionConnectionGene { SourceIsHidden = true, SourceId = 1, TargetId = 0, Weight = 1 });
        Assert.That(new EvolutionBrain(genome, Rules).ConnectionCount, Is.EqualTo(0));
    }
}
