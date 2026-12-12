using System.Buffers.Binary;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EvolutionTestWorld;

namespace Beyon2Reason.Test;

public class EvolutionWorldInvariantTests
{
    [Test]
    public void TheSameSeedGivesTheSameWorldAndAnotherSeedDoesNot()
    {
        var first = new EvolutionWorld(new EvolutionRules(), 11);
        var second = new EvolutionWorld(new EvolutionRules(), 11);
        var other = new EvolutionWorld(new EvolutionRules(), 12);
        Advance(first, 600);
        Advance(second, 600);
        Advance(other, 600);
        Assert.That(first.StateHash(), Is.EqualTo(second.StateHash()));
        Assert.That(first.StateHash(), Is.Not.EqualTo(other.StateHash()));
    }

    [Test]
    public void ResetGivesTheWorldOfThatSeedAgain()
    {
        var world = new EvolutionWorld(new EvolutionRules(), 3);
        Advance(world, 200);
        world.Reset(3);
        Advance(world, 200);
        var fresh = new EvolutionWorld(new EvolutionRules(), 3);
        Advance(fresh, 200);
        Assert.That(world.StateHash(), Is.EqualTo(fresh.StateHash()));
    }

    [Test]
    public void TheDefaultWorldStartsWithPlantsGrazersHuntersAndSources()
    {
        var world = new EvolutionWorld(new EvolutionRules(), 1);
        var rules = world.Rules;
        Assert.That(world.OrganismCount, Is.EqualTo(rules.StartingPlantCount + rules.StartingGrazerCount + rules.StartingHunterCount));
        Assert.That(world.EntropySourceCount, Is.EqualTo(rules.StartingEntropySourceCount));
        Assert.That(world.SpeciesCount, Is.EqualTo(3));
    }

    [Test]
    public void AThousandTicksKeepEveryInvariant()
    {
        var world = new EvolutionWorld(new EvolutionRules(), 2);
        for (int block = 0; block < 12; block++)
        {
            Advance(world, 150);
            AssertInvariants(world);
        }
    }

    public static void AssertInvariants(EvolutionWorld world)
    {
        var rules = world.Rules;
        foreach (var dot in world.Dots)
        {
            Assert.That(float.IsFinite(dot.PositionX) && float.IsFinite(dot.PositionY) && float.IsFinite(dot.Angle), Is.True, "finite");
            Assert.That(dot.PositionX, Is.InRange(0, rules.WorldWidth));
            Assert.That(dot.PositionY, Is.InRange(0, rules.WorldHeight));
            Assert.That(dot.IsDestroyed, Is.False, "destroyed dots are removed at the end of a tick");
            Assert.That(dot.Health, Is.InRange(0.0001f, dot.MaximumHealth));
        }
        Assert.That(world.DotCount, Is.LessThanOrEqualTo(rules.MaximumDotCount));
        Assert.That(world.OrganismCount, Is.LessThanOrEqualTo(rules.MaximumOrganismCount));
        Assert.That(world.PhotonCount, Is.LessThanOrEqualTo(rules.MaximumPhotonCount));

        foreach (var organism in world.Organisms)
        {
            Assert.That(organism.IsAlive, Is.True);
            Assert.That(organism.Energy, Is.InRange(0, organism.EnergyCapacity + 0.001f));
            Assert.That(organism.Slots[0], Is.SameAs(organism.Core));
            Assert.That(world.Dots, Does.Contain(organism.Core));
            for (int nodeIndex = 0; nodeIndex < organism.Slots.Length; nodeIndex++)
            {
                var slot = organism.Slots[nodeIndex];
                if (slot == null) continue;
                Assert.That(slot.Organism, Is.SameAs(organism));
                Assert.That(slot.NodeIndex, Is.EqualTo(nodeIndex));
            }
            foreach (var extra in organism.ExtraDots)
            {
                Assert.That(extra.Organism, Is.SameAs(organism));
                Assert.That(extra.NodeIndex, Is.EqualTo(-1));
            }
            Assert.That(organism.ExtraDots.Count, Is.LessThanOrEqualTo(rules.MaximumExtraDotsPerOrganism));
        }
        Assert.That(world.Dots.Count(dot => dot.Organism is not null), Is.EqualTo(world.Organisms.Sum(organism => organism.Slots.Count(slot => slot != null) + organism.ExtraDots.Count)),
            "every dot an organism owns is in the world, and the world holds no dot an organism does not know");
        Assert.That(world.SpeciesCount, Is.LessThanOrEqualTo(world.OrganismCount));
    }

    [Test]
    public void TheFrameHasTheDocumentedLayout()
    {
        var world = new EvolutionWorld(new EvolutionRules(), 4);
        Advance(world, 120);
        int size = world.FrameSizeInBytes();
        var buffer = new byte[size];
        int written = world.WriteFrame(buffer, 777, isPaused: true, speed: 4, ticksPerSecond: 30);
        Assert.That(written, Is.EqualTo(size));

        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0)), Is.EqualTo(EvolutionSnapshotLayout.Magic));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(4)), Is.EqualTo(120));
        uint dotCount = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(8));
        uint bondCount = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(12));
        Assert.That(dotCount, Is.EqualTo(world.DotCount));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(16)), Is.EqualTo(world.PhotonCount));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(20)), Is.EqualTo(world.EntropySourceCount));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(24)), Is.EqualTo(777));
        Assert.That(BinaryPrimitives.ReadSingleLittleEndian(buffer.AsSpan(28)), Is.EqualTo(world.Rules.WorldWidth));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(36)), Is.EqualTo(30));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(40)), Is.EqualTo(EvolutionSnapshotLayout.PausedFlag));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(44)), Is.EqualTo(4));

        // the first dot, and the bond list
        var firstDot = world.Dots[0];
        int dotOffset = EvolutionSnapshotLayout.HeaderSizeInBytes;
        Assert.That(BinaryPrimitives.ReadSingleLittleEndian(buffer.AsSpan(dotOffset)), Is.EqualTo(firstDot.PositionX));
        uint meta = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(dotOffset + 12));
        Assert.That(EvolutionSnapshotLayout.DotTypeOf(meta), Is.EqualTo((int)firstDot.DotType));
        Assert.That(EvolutionSnapshotLayout.IsLooseFood(meta), Is.EqualTo(firstDot.Organism == null));
        Assert.That(EvolutionSnapshotLayout.SpeciesOf(meta), Is.EqualTo(firstDot.Organism?.SpeciesId & 0xFFFF ?? 0));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(dotOffset + 16)), Is.EqualTo(firstDot.Organism == null ? EvolutionSnapshotLayout.NoOrganism : (uint)firstDot.Organism.Id));

        int bondOffset = EvolutionSnapshotLayout.HeaderSizeInBytes + (int)dotCount * EvolutionSnapshotLayout.DotSizeInBytes;
        Assert.That(bondCount, Is.GreaterThan(0));
        for (int bondIndex = 0; bondIndex < bondCount; bondIndex++)
        {
            uint child = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(bondOffset + bondIndex * 8));
            uint parent = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(bondOffset + bondIndex * 8 + 4));
            Assert.That(child, Is.LessThan(dotCount));
            Assert.That(parent, Is.LessThan(dotCount));
            Assert.That(world.Dots[(int)child].Parent, Is.SameAs(world.Dots[(int)parent]));
        }
    }

    [Test]
    public void TheMetaWordPacksAndUnpacks()
    {
        uint meta = EvolutionSnapshotLayout.BuildMeta((int)EvolutionDotType.Leaf, 5, true, 70000);
        Assert.That(EvolutionSnapshotLayout.DotTypeOf(meta), Is.EqualTo((int)EvolutionDotType.Leaf));
        Assert.That(EvolutionSnapshotLayout.HealthStepsOf(meta), Is.EqualTo(5));
        Assert.That(EvolutionSnapshotLayout.IsLooseFood(meta), Is.True);
        Assert.That(EvolutionSnapshotLayout.SpeciesOf(meta), Is.EqualTo(70000 & 0xFFFF));
    }

    [Test]
    public void TheStatisticsCountWhatIsThere()
    {
        var world = new EvolutionWorld(new EvolutionRules(), 1);
        Advance(world, 30);
        var statistics = world.GetStatistics();
        Assert.That(statistics.Organisms, Is.EqualTo(world.OrganismCount));
        Assert.That(statistics.Dots, Is.EqualTo(world.DotCount));
        Assert.That(statistics.DotsByType.Values.Sum(), Is.EqualTo(world.DotCount));
        Assert.That(statistics.OrganismsWith["core"], Is.EqualTo(world.OrganismCount));
        Assert.That(statistics.OrganismsWith["leaf"], Is.GreaterThanOrEqualTo(world.Rules.StartingPlantCount - 2));
        Assert.That(statistics.TopSpecies.Sum(species => species.Population), Is.EqualTo(world.OrganismCount));
        Assert.That(statistics.TopSpecies[0].Population, Is.GreaterThanOrEqualTo(statistics.TopSpecies[^1].Population));
    }

    [Test]
    public void AnOrganismCanBeInspectedAndAMissingOneIsReported()
    {
        var world = new EvolutionWorld(new EvolutionRules(), 1);
        var grazer = world.Organisms.First(organism => organism.Genome.Body.Any(gene => gene.DotType == EvolutionDotType.Brain));
        var detail = world.DescribeOrganism(grazer.Id);
        Assert.That(detail.Found, Is.True);
        Assert.That(detail.OutputNeurons, Is.GreaterThan(0));
        Assert.That(detail.Body["core"], Is.EqualTo(1));
        Assert.That(world.DescribeOrganism(999999).Found, Is.False);
    }
}
