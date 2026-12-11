using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class EvolutionGenomeTests
{
    static readonly EvolutionRules Rules = new();

    static void AssertBodyIsATree(EvolutionGenome genome)
    {
        Assert.That(genome.Body[0].DotType, Is.EqualTo(EvolutionDotType.Core));
        Assert.That(genome.Body[0].ParentIndex, Is.EqualTo(-1));
        for (int nodeIndex = 1; nodeIndex < genome.Body.Count; nodeIndex++)
        {
            Assert.That(genome.Body[nodeIndex].ParentIndex, Is.InRange(0, nodeIndex - 1), $"node {nodeIndex} hangs on an earlier node");
            Assert.That(genome.Body[nodeIndex].DotType, Is.Not.EqualTo(EvolutionDotType.Core), "only node 0 is a core");
        }
    }

    [TestCaseSource(typeof(EvolutionSeedGenomes), nameof(EvolutionSeedGenomes.Names))]
    public void EverySeedIsAValidTree(string seedName)
    {
        AssertBodyIsATree(EvolutionSeedGenomes.Create(seedName, Rules));
    }

    [Test]
    public void AnUnknownSeedIsRefused()
    {
        var exception = Assert.Throws<ArgumentException>(() => EvolutionSeedGenomes.Create("dragon", Rules));
        Assert.That(exception!.Message, Does.Contain("plant"));
    }

    [Test]
    public void TheDistanceToItselfIsZeroAndItIsSymmetric()
    {
        var plant = EvolutionSeedGenomes.Create("plant", Rules);
        var grazer = EvolutionSeedGenomes.Create("grazer", Rules);
        Assert.That(EvolutionGenomeComparer.Distance(plant, plant.Clone()), Is.EqualTo(0));
        Assert.That(EvolutionGenomeComparer.Distance(plant, grazer), Is.EqualTo(EvolutionGenomeComparer.Distance(grazer, plant)).Within(0.0001));
    }

    [Test]
    public void TheSeedsAreDifferentKindsFromEachOther()
    {
        foreach (var first in EvolutionSeedGenomes.Names)
            foreach (var second in EvolutionSeedGenomes.Names.Where(name => name != first))
                Assert.That(EvolutionGenomeComparer.Distance(EvolutionSeedGenomes.Create(first, Rules), EvolutionSeedGenomes.Create(second, Rules)),
                    Is.GreaterThan(Rules.SameKindDistance), $"{first} vs {second}");
    }

    [Test]
    public void AGenomeThatNeverMutatesIsCopiedExactly()
    {
        var parent = EvolutionSeedGenomes.Create("grazer", Rules);
        parent.MutationChance = 0;
        var mutator = new EvolutionGenomeMutator(Rules, new Random(1));
        for (int attempt = 0; attempt < 50; attempt++)
            Assert.That(EvolutionGenomeComparer.Distance(parent, mutator.CreateOffspringGenome(parent)), Is.EqualTo(0));
    }

    [Test]
    public void OffspringIsNeverTheSameObjectAsItsParent()
    {
        var parent = EvolutionSeedGenomes.Create("plant", Rules);
        var offspring = new EvolutionGenomeMutator(Rules, new Random(1)).CreateOffspringGenome(parent);
        Assert.That(offspring, Is.Not.SameAs(parent));
        Assert.That(offspring.Body, Is.Not.SameAs(parent.Body));
        Assert.That(offspring.Body[1], Is.Not.SameAs(parent.Body[1]));
    }

    [Test]
    public void ManyMutationsKeepTheBodyAValidTreeAndChangeSomething()
    {
        var genome = EvolutionSeedGenomes.Create("grazer", Rules);
        genome.MutationChance = 1;
        var mutator = new EvolutionGenomeMutator(Rules, new Random(7));
        var changed = 0;
        for (int generation = 0; generation < 400; generation++)
        {
            var next = mutator.CreateOffspringGenome(genome);
            AssertBodyIsATree(next);
            Assert.That(next.Body.Count, Is.LessThanOrEqualTo(Rules.MaximumDotsPerGenome));
            Assert.That(next.MutationChance, Is.InRange(0.1f, 0.95f).Or.EqualTo(1f));
            Assert.That(next.ReproductionCooldownSeconds, Is.InRange(Rules.MinimumReproductionCooldownSeconds, Rules.MaximumReproductionCooldownSeconds));
            if (EvolutionGenomeComparer.Distance(next, genome) > 0)
                changed++;
            genome = next;
            genome.MutationChance = 1;
        }
        Assert.That(changed, Is.GreaterThan(300));
    }

    [Test]
    public void MutationsCanGrowAndShrinkTheBrainButTheInputAndOutputCountsFollowTheBody()
    {
        var genome = EvolutionSeedGenomes.Create("grazer", Rules);
        genome.MutationChance = 1;
        var mutator = new EvolutionGenomeMutator(Rules, new Random(3));
        bool sawHidden = false;
        for (int generation = 0; generation < 600; generation++)
        {
            genome = mutator.CreateOffspringGenome(genome);
            genome.MutationChance = 1;
            var brain = new EvolutionBrain(genome, Rules);
            int expectedInputs = genome.Body.Sum(gene => EvolutionChannels.InputChannelCount(gene.DotType, Rules));
            int expectedOutputs = genome.Body.Sum(gene => EvolutionChannels.OutputChannelCount(gene.DotType));
            Assert.That(brain.InputCount, Is.EqualTo(expectedInputs));
            Assert.That(brain.OutputCount, Is.EqualTo(expectedOutputs));
            sawHidden |= genome.HiddenNeuronCount > 0;
        }
        Assert.That(sawHidden, Is.True);
    }

    [Test]
    public void ADifferentKindAppearsAfterEnoughChanges()
    {
        var parent = EvolutionSeedGenomes.Create("plant", Rules);
        var far = parent.Clone();
        for (int index = 0; index < 5; index++)
            far.Body.Add(new EvolutionBodyGene { DotType = EvolutionDotType.Mouth, ParentIndex = 0, Angle = index });
        Assert.That(EvolutionGenomeComparer.Distance(parent, far), Is.GreaterThan(Rules.SameKindDistance));

        var near = parent.Clone();
        near.Body[2].Angle += 0.2f;
        Assert.That(EvolutionGenomeComparer.Distance(parent, near), Is.LessThan(Rules.SameKindDistance));
    }
}
