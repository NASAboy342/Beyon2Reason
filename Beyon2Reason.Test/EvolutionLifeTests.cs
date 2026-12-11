using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EvolutionTestWorld;

namespace Beyon2Reason.Test;

public class EvolutionLifeTests
{
    static int FatCount(EvolutionOrganism organism) => organism.ExtraDots.Count(dot => dot.DotType == EvolutionDotType.Fat && !dot.IsDestroyed);

    [Test]
    public void TheEnergyCapacityIsTwoPlusThreeForEveryStorageDot()
    {
        var world = CreateEmpty();
        var plain = Spawn(world, Genome((EvolutionDotType.Leaf, 0, 0)));
        var stocky = Spawn(world, Genome((EvolutionDotType.EnergyStorage, 0, 0), (EvolutionDotType.EnergyStorage, 0, 2)), 500, 500);
        Advance(world, 2);
        Assert.That(plain.EnergyCapacity, Is.EqualTo(2));
        Assert.That(stocky.EnergyCapacity, Is.EqualTo(8));
    }

    [Test]
    public void AFullPoolWithAStorageDotMakesFatNextToIt()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.EnergyStorage, 0, 0)));
        organism.Energy = organism.EnergyCapacity;
        organism.PendingOverflow = 1;
        AdvanceSeconds(world, 1);
        Assert.That(FatCount(organism), Is.EqualTo(1));
        var fat = organism.ExtraDots.Single();
        Assert.That(fat.Parent, Is.SameAs(First(organism, EvolutionDotType.EnergyStorage)));
        Assert.That(fat.NutritionValue, Is.EqualTo(world.Rules.For(EvolutionDotType.Fat).Nutrition));
    }

    [Test]
    public void WithoutAStorageDotTheOverflowIsLost()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.Wood, 0, 0)));
        organism.Energy = organism.EnergyCapacity;
        organism.PendingOverflow = 2;
        AdvanceSeconds(world, 2);
        Assert.That(organism.ExtraDots, Is.Empty);
    }

    [Test]
    public void FatStacksInAChainWhenThereIsNoRoomAroundTheStorageDot()
    {
        var rules = QuietRules();
        rules.MaximumExtraDotsPerOrganism = 40;
        var world = CreateEmpty(rules);
        var organism = Spawn(world, Genome((EvolutionDotType.EnergyStorage, 0, 0)));
        for (int fatIndex = 0; fatIndex < 16; fatIndex++)
        {
            organism.Energy = organism.EnergyCapacity;
            organism.PendingOverflow = 1;
            AdvanceSeconds(world, 0.7f);
        }
        Assert.That(FatCount(organism), Is.GreaterThanOrEqualTo(14));
        Assert.That(organism.ExtraDots.Any(dot => dot.Parent is { DotType: EvolutionDotType.Fat }), Is.True, "some fat hangs on other fat");
    }

    [Test]
    public void AHungryOrganismBurnsItsFatLater()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.EnergyStorage, 0, 0)));
        organism.Energy = organism.EnergyCapacity;
        organism.PendingOverflow = 1;
        AdvanceSeconds(world, 1);
        Assert.That(FatCount(organism), Is.EqualTo(1));

        organism.Energy = 0.1f;
        AdvanceSeconds(world, 0.5f);
        Assert.That(FatCount(organism), Is.EqualTo(0));
        Assert.That(organism.Energy, Is.GreaterThan(0.9f));
    }

    [Test]
    public void ADamagedDotHealsAfterItsCooldownAndArmorTakesMuchLonger()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.Wood, 0, 0), (EvolutionDotType.Armor, 0, 2)));
        var wood = First(organism, EvolutionDotType.Wood);
        var armor = First(organism, EvolutionDotType.Armor);
        wood.Health = 1;
        armor.Health = 1;
        wood.LastDamageSeconds = armor.LastDamageSeconds = world.Seconds;

        AdvanceSeconds(world, 4);
        Assert.That(wood.Health, Is.EqualTo(2), "wood healed");
        Assert.That(armor.Health, Is.EqualTo(1), "armor has not yet");
        AdvanceSeconds(world, 6);
        Assert.That(armor.Health, Is.GreaterThanOrEqualTo(2));
        Assert.That(world.Rules.For(EvolutionDotType.Armor).HealCooldownSeconds, Is.GreaterThan(world.Rules.For(EvolutionDotType.Wood).HealCooldownSeconds));
    }

    [Test]
    public void ANewbornCoreGrowsItsWholeBodyFromTheEnergyItWasGiven()
    {
        var world = CreateEmpty();
        var seed = EvolutionSeedGenomes.Create("plant", world.Rules);
        var newborn = Spawn(world, seed, fullyGrown: false, energy: 2);
        Assert.That(newborn.Slots.Count(slot => slot != null), Is.EqualTo(1));
        AdvanceSeconds(world, 8);
        Assert.That(newborn.Slots.All(slot => slot != null), Is.True);
    }

    [Test]
    public void GrowingIsPaidForAndWaitsWhenThereIsNoEnergy()
    {
        var world = CreateEmpty();
        var newborn = Spawn(world, EvolutionSeedGenomes.Create("plant", world.Rules), fullyGrown: false, energy: 0.1f);
        AdvanceSeconds(world, 5);
        Assert.That(newborn.Slots.Count(slot => slot != null), Is.EqualTo(1), "0.1 energy buys nothing");
    }

    [Test]
    public void ADestroyedDotIsRegrownByTheCore()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, EvolutionSeedGenomes.Create("plant", world.Rules));
        organism.Energy = organism.EnergyCapacity;
        var victim = organism.Slots[3]!;
        victim.IsDestroyed = true;
        Advance(world, 2);
        Assert.That(organism.Slots[3], Is.Null.Or.Not.SameAs(victim));
        AdvanceSeconds(world, 3);
        Assert.That(organism.Slots[3], Is.Not.Null);
        Assert.That(organism.Slots[3]!.IsDestroyed, Is.False);
        Assert.That(organism.Slots[3], Is.Not.SameAs(victim));
    }

    [Test]
    public void DotsThatLosttheirParentAreBondedToItsReplacement()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, EvolutionSeedGenomes.Create("plant", world.Rules)); // node 1 is wood, nodes 2 and 3 hang on it
        organism.Energy = organism.EnergyCapacity;
        var oldWood = organism.Slots[1]!;
        var orphan = organism.Slots[2]!;
        oldWood.IsDestroyed = true;
        Advance(world, 1);
        Assert.That(orphan.IsDestroyed, Is.False, "the outside of the body survives");
        AdvanceSeconds(world, 3);
        Assert.That(organism.Slots[1], Is.Not.Null.And.Not.SameAs(oldWood));
        Assert.That(orphan.Parent, Is.SameAs(organism.Slots[1]));
    }

    [Test]
    public void ACompleteBodyWithEnoughEnergyMakesACopyThatStartsAsAnEgg()
    {
        var world = CreateEmpty();
        var genome = EvolutionSeedGenomes.Create("plant", world.Rules);
        genome.MutationChance = 0;
        genome.ReproductionCooldownSeconds = 5;
        var parent = Spawn(world, genome);
        parent.ReproductionCooldownSeconds = 0;
        parent.Energy = parent.EnergyCapacity;
        Advance(world, 2);

        Assert.That(world.OrganismCount, Is.EqualTo(2));
        var child = world.Organisms.Single(organism => organism != parent);
        Assert.That(child.ParentId, Is.EqualTo(parent.Id));
        Assert.That(child.Generation, Is.EqualTo(1));
        Assert.That(child.SpeciesId, Is.EqualTo(parent.SpeciesId), "an exact copy is the same kind");
        Assert.That(child.Slots.Count(slot => slot != null && !slot.IsDestroyed), Is.LessThanOrEqualTo(2), "just born: a core, growing");
        Assert.That(parent.Children, Is.EqualTo(1));
    }

    [Test]
    public void ACopyNeedsTheCooldownToBeOverAgain()
    {
        var world = CreateEmpty();
        var genome = EvolutionSeedGenomes.Create("plant", world.Rules);
        genome.MutationChance = 0;
        genome.ReproductionCooldownSeconds = 20;
        var parent = Spawn(world, genome);
        parent.ReproductionCooldownSeconds = 0;
        for (int tickIndex = 0; tickIndex < 30 * 10; tickIndex++)
        {
            parent.Energy = parent.EnergyCapacity;
            world.AdvanceOneTick(SecondsPerTick);
        }
        Assert.That(parent.Children, Is.EqualTo(1), "one child in the first ten seconds, then it waits about 20");
    }

    [Test]
    public void NoCopyIsMadeWhileADotIsMissing()
    {
        var rules = QuietRules();
        rules.DotTypes[EvolutionDotType.Leaf].BuildCost = 100; // it can never be paid, so the missing dot stays missing
        var world = CreateEmpty(rules);
        var genome = EvolutionSeedGenomes.Create("plant", rules);
        genome.ReproductionCooldownSeconds = 5;
        var parent = Spawn(world, genome);
        parent.ReproductionCooldownSeconds = 0;
        parent.Slots[3]!.IsDestroyed = true;
        for (int tickIndex = 0; tickIndex < 30 * 10; tickIndex++)
        {
            parent.Energy = parent.EnergyCapacity;
            world.AdvanceOneTick(SecondsPerTick);
        }
        Assert.That(world.OrganismCount, Is.EqualTo(1));
    }

    [Test]
    public void AFarAwayGenomeIsANewKindAndACloseOneIsTheSameKind()
    {
        var world = CreateEmpty();
        var parent = Spawn(world, EvolutionSeedGenomes.Create("plant", world.Rules));
        var close = EvolutionSeedGenomes.Create("plant", world.Rules);
        close.Body[2].Angle += 0.2f;
        var far = EvolutionSeedGenomes.Create("plant", world.Rules);
        for (int index = 0; index < 6; index++)
            far.Body.Add(new EvolutionBodyGene { DotType = EvolutionDotType.Mouth, ParentIndex = 0, Angle = index });

        var closeChild = world.SpawnOrganism(close, 100, 100, false, 1, parent.Id, parent.SpeciesId);
        var farChild = world.SpawnOrganism(far, 200, 200, false, 1, parent.Id, parent.SpeciesId);
        Assert.That(closeChild.SpeciesId, Is.EqualTo(parent.SpeciesId));
        Assert.That(farChild.SpeciesId, Is.Not.EqualTo(parent.SpeciesId));
        Assert.That(world.SpeciesCount, Is.EqualTo(2));
    }

    [Test]
    public void ALeafThatNeverSeesAPhotonBecomesWood()
    {
        var rules = QuietRules();
        rules.UnlitSecondsBeforeWood = 2;
        var world = CreateEmpty(rules);
        var organism = Spawn(world, Genome((EvolutionDotType.Leaf, 0, 0)));
        var leaf = First(organism, EvolutionDotType.Leaf);
        AdvanceSeconds(world, 1);
        Assert.That(leaf.DotType, Is.EqualTo(EvolutionDotType.Leaf));
        AdvanceSeconds(world, 2);
        Assert.That(leaf.DotType, Is.EqualTo(EvolutionDotType.Wood));
        Assert.That(leaf.MaximumHealth, Is.EqualTo(2));
    }

    [Test]
    public void AFullLitPlantGrowsMoreLeaves()
    {
        var rules = QuietRules();
        rules.StartingEntropySourceCount = 0;
        var world = CreateEmpty(rules);
        world.AddEntropySource(300, 300);
        var plant = Spawn(world, EvolutionSeedGenomes.Create("plant", rules));
        for (int tickIndex = 0; tickIndex < 30 * 12; tickIndex++)
        {
            plant.Energy = plant.EnergyCapacity;
            world.AdvanceOneTick(SecondsPerTick);
        }
        Assert.That(plant.ExtraDots.Count(dot => dot.DotType == EvolutionDotType.Leaf), Is.GreaterThan(0));
        Assert.That(plant.ExtraDots.Count, Is.LessThanOrEqualTo(rules.MaximumExtraDotsPerOrganism));
    }

    [Test]
    public void DestroyingTheCoreKillsTheOrganismAndItsDotsBecomeFoodThatFades()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, EvolutionSeedGenomes.Create("plant", world.Rules));
        organism.Core.IsDestroyed = true;
        Advance(world, 1);
        Assert.That(world.OrganismCount, Is.EqualTo(0));
        Assert.That(world.SpeciesCount, Is.EqualTo(0));
        Assert.That(world.Dots, Is.Not.Empty);
        Assert.That(world.Dots.All(dot => dot.Organism == null), Is.True, "loose food now");
        AdvanceSeconds(world, world.Rules.CorpseDecaySeconds * 2);
        Assert.That(world.Dots, Is.Empty);
    }

    [Test]
    public void AnEmptyPoolForTooLongKills()
    {
        var rules = QuietRules();
        rules.StarvationSecondsBeforeDeath = 2;
        var world = CreateEmpty(rules);
        var organism = Spawn(world, Genome((EvolutionDotType.Wood, 0, 0)), energy: 0);
        AdvanceSeconds(world, 1);
        Assert.That(organism.IsAlive, Is.True);
        AdvanceSeconds(world, 3);
        Assert.That(organism.IsAlive, Is.False);
        Assert.That(world.GetStatistics().DeathsByStarvation, Is.EqualTo(1));
    }

    [Test]
    public void OldAgeKills()
    {
        var rules = QuietRules();
        rules.MaximumAgeSeconds = 3;
        var world = CreateEmpty(rules);
        var organism = Spawn(world, Genome((EvolutionDotType.Wood, 0, 0)));
        organism.Energy = organism.EnergyCapacity;
        for (int tickIndex = 0; tickIndex < 30 * 5; tickIndex++)
        {
            organism.Energy = organism.EnergyCapacity;
            world.AdvanceOneTick(SecondsPerTick);
        }
        Assert.That(organism.IsAlive, Is.False);
        Assert.That(world.GetStatistics().DeathsByAge, Is.EqualTo(1));
    }

    [Test]
    public void BeingAliveCostsEnergyAndABrainCostsMore()
    {
        var world = CreateEmpty();
        var plain = Spawn(world, Genome((EvolutionDotType.Wood, 0, 0), (EvolutionDotType.Wood, 0, 2)), 200, 200);
        var thinker = Spawn(world, Genome((EvolutionDotType.Brain, 0, 0), (EvolutionDotType.Wood, 0, 2)), 600, 600);
        plain.Energy = thinker.Energy = 2;
        AdvanceSeconds(world, 10);
        Assert.That(plain.Energy, Is.LessThan(2));
        Assert.That(thinker.Energy, Is.LessThan(plain.Energy));
    }

    [Test]
    public void SmiteDestroysEveryDotInTheDisc()
    {
        var world = CreateEmpty();
        Spawn(world, EvolutionSeedGenomes.Create("plant", world.Rules), 100, 100);
        var survivor = Spawn(world, EvolutionSeedGenomes.Create("plant", world.Rules), 700, 700);
        int destroyed = world.Smite(100, 100, 30);
        Assert.That(destroyed, Is.GreaterThan(0));
        Assert.That(world.OrganismCount, Is.EqualTo(1));
        Assert.That(world.Organisms.Single(), Is.SameAs(survivor));
    }
}
