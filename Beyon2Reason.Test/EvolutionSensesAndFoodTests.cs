using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EvolutionTestWorld;

namespace Beyon2Reason.Test;

public class EvolutionSensesAndFoodTests
{
    /// <summary>Puts a dot of another organism right beside the mouth, as if they had just touched.</summary>
    static void PlaceBeside(EvolutionDot target, EvolutionDot mouth)
    {
        target.PositionX = mouth.PositionX + mouth.Radius + target.Radius + 0.1f;
        target.PositionY = mouth.PositionY;
        target.VelocityX = target.VelocityY = 0;
    }

    static EvolutionGenome BiterGenome() => Genome((EvolutionDotType.Mouth, 0, 0));

    /// <summary>A body that is a different kind from the small test bodies (a kind is a genome within a distance of 3, and every extra dot is one step).</summary>
    static EvolutionGenome StrangerGenome(EvolutionDotType firstDotType) => Genome(
        (firstDotType, 0, 1), (EvolutionDotType.Wood, 0, 2), (EvolutionDotType.Wood, 0, 3), (EvolutionDotType.Wood, 0, 4), (EvolutionDotType.Wood, 0, 5), (EvolutionDotType.Wood, 0, 6));

    [Test]
    public void AMouthTakesOneHealthPointAtATimeFromADifferentKind()
    {
        var world = CreateEmpty();
        var biter = Spawn(world, BiterGenome(), 300, 300);
        var prey = Spawn(world, StrangerGenome(EvolutionDotType.Armor), 700, 700);
        var mouth = First(biter, EvolutionDotType.Mouth);
        var armor = First(prey, EvolutionDotType.Armor);
        mouth.BiteCooldown = 0;
        PlaceBeside(armor, mouth);
        world.AdvanceOneTick(SecondsPerTick);
        Assert.That(armor.Health, Is.EqualTo(2), "armor has 3, one bite takes 1");
    }

    [Test]
    public void AMouthNeedsItsCooldownBetweenBites()
    {
        var world = CreateEmpty();
        var biter = Spawn(world, BiterGenome(), 300, 300);
        var prey = Spawn(world, StrangerGenome(EvolutionDotType.Armor), 700, 700);
        var mouth = First(biter, EvolutionDotType.Mouth);
        var armor = First(prey, EvolutionDotType.Armor);
        mouth.BiteCooldown = 0;
        for (int tickIndex = 0; tickIndex < 10; tickIndex++)
        {
            PlaceBeside(armor, mouth);
            world.AdvanceOneTick(SecondsPerTick);
        }
        Assert.That(armor.Health, Is.EqualTo(2), "ten ticks (a third of a second) allow one bite");
    }

    [Test]
    public void ADotWhoseHealthReachesZeroIsConsumedAndItsEnergyGoesToTheEater()
    {
        var world = CreateEmpty();
        var biter = Spawn(world, BiterGenome(), 300, 300, energy: 0.5f);
        var prey = Spawn(world, StrangerGenome(EvolutionDotType.Leaf), 700, 700);
        var mouth = First(biter, EvolutionDotType.Mouth);
        var leaf = First(prey, EvolutionDotType.Leaf);
        mouth.BiteCooldown = 0;
        PlaceBeside(leaf, mouth);
        float energyBefore = biter.Energy;
        world.AdvanceOneTick(SecondsPerTick);
        Assert.That(world.Dots, Does.Not.Contain(leaf), "a leaf has 1 health: gone");
        Assert.That(biter.Energy - energyBefore, Is.EqualTo(world.Rules.For(EvolutionDotType.Leaf).Nutrition).Within(0.01));
    }

    [Test]
    public void AMouthNeverBitesItsOwnBody()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.Mouth, 0, 0), (EvolutionDotType.Wood, 0, 1)), 300, 300);
        AdvanceSeconds(world, 5);
        Assert.That(First(organism, EvolutionDotType.Wood).Health, Is.EqualTo(2));
        Assert.That(organism.Core.Health, Is.EqualTo(1));
    }

    [Test]
    public void AMouthNeverBitesItsOwnKind()
    {
        var world = CreateEmpty();
        var firstGenome = Genome((EvolutionDotType.Mouth, 0, 0));
        var first = Spawn(world, firstGenome, 300, 300);
        var second = Spawn(world, firstGenome.Clone(), 700, 700);
        Assert.That(second.SpeciesId, Is.EqualTo(first.SpeciesId));
        var mouth = First(first, EvolutionDotType.Mouth);
        mouth.BiteCooldown = 0;
        for (int tickIndex = 0; tickIndex < 30 * 3; tickIndex++)
        {
            PlaceBeside(second.Core, mouth);
            world.AdvanceOneTick(SecondsPerTick);
        }
        Assert.That(second.Core.Health, Is.EqualTo(1));
        Assert.That(second.IsAlive, Is.True);
    }

    [Test]
    public void AMouthEatsLooseFatAndGainsItsEnergy()
    {
        var world = CreateEmpty();
        var biter = Spawn(world, BiterGenome(), 300, 300, energy: 0.2f);
        var mouth = First(biter, EvolutionDotType.Mouth);
        mouth.BiteCooldown = 0;
        world.DropFood(mouth.PositionX + 2.1f, mouth.PositionY, 1);
        Assert.That(world.Dots.Count(dot => dot.Organism == null), Is.EqualTo(1));
        var food = world.Dots.Single(dot => dot.Organism == null);
        food.PositionX = mouth.PositionX + 2.1f;
        food.PositionY = mouth.PositionY;
        world.AdvanceOneTick(SecondsPerTick);
        Assert.That(world.Dots.Count(dot => dot.Organism == null), Is.EqualTo(0));
        Assert.That(biter.Energy, Is.GreaterThan(1));
    }

    [Test]
    public void LooseFoodFadesAwayByItself()
    {
        var world = CreateEmpty();
        world.DropFood(100, 100, 5);
        Assert.That(world.DotCount, Is.EqualTo(5));
        AdvanceSeconds(world, world.Rules.CorpseDecaySeconds * 3 + 1);
        Assert.That(world.DotCount, Is.EqualTo(0));
    }

    // ---------------------------------------------------------------- photons

    [Test]
    public void ASourceGivesOffPhotonsUntilTheLimit()
    {
        var rules = QuietRules();
        rules.MaximumPhotonCount = 100;
        var world = CreateEmpty(rules);
        world.AddEntropySource(450, 450);
        AdvanceSeconds(world, 5);
        Assert.That(world.PhotonCount, Is.EqualTo(100));
        AdvanceSeconds(world, 2);
        Assert.That(world.PhotonCount, Is.EqualTo(100), "it stops at the maximum");
    }

    [Test]
    public void PhotonsGoThroughEverythingExceptLeaves()
    {
        var emptyWorld = CreateEmpty();
        emptyWorld.AddEntropySource(450, 450);
        var crowdedWorld = CreateEmpty();
        crowdedWorld.AddEntropySource(450, 450);
        Spawn(crowdedWorld, Genome((EvolutionDotType.Wood, 0, 0), (EvolutionDotType.Armor, 0, 1), (EvolutionDotType.Mouth, 0, 2), (EvolutionDotType.Brain, 0, 3), (EvolutionDotType.EnergyStorage, 0, 4), (EvolutionDotType.Radar, 0, 5)), 450, 450);
        AdvanceSeconds(emptyWorld, 3);
        AdvanceSeconds(crowdedWorld, 3);
        Assert.That(crowdedWorld.PhotonCount, Is.EqualTo(emptyWorld.PhotonCount));
    }

    [Test]
    public void ALeafAbsorbsPhotonsAndTurnsThemIntoEnergy()
    {
        var world = CreateEmpty();
        world.AddEntropySource(450, 450);
        var plant = Spawn(world, Genome((EvolutionDotType.Leaf, 0, 0), (EvolutionDotType.Leaf, 0, 2), (EvolutionDotType.Leaf, 0, 4)), 450, 450, energy: 0);
        AdvanceSeconds(world, 2);
        Assert.That(plant.Energy, Is.GreaterThan(0.5f));
        Assert.That(world.PhotonCount, Is.LessThan(140), "the leaves took some");
    }

    [Test]
    public void LeavesStopTheLightFromReachingWhatIsBehindThem()
    {
        var shadowRules = QuietRules();
        var world = CreateEmpty(shadowRules);
        world.AddEntropySource(100, 450);
        var front = Spawn(world, Genome((EvolutionDotType.Leaf, 0, 0), (EvolutionDotType.Leaf, 0, 1), (EvolutionDotType.Leaf, 0, 2), (EvolutionDotType.Leaf, 0, 3), (EvolutionDotType.Leaf, 0, 4), (EvolutionDotType.Leaf, 0, 5)), 110, 450, energy: 0);
        var behind = Spawn(world, Genome((EvolutionDotType.Leaf, 0, 0)), 140, 450, energy: 0);
        AdvanceSeconds(world, 8);
        Assert.That(front.Energy, Is.GreaterThan(behind.Energy), "the leaf in front takes the photons first");
    }

    [Test]
    public void LightPushesLeavesAwayFromTheSourceAndOtherDotsFeelNothing()
    {
        float DistanceAfter(EvolutionDotType dotType, float photonPush)
        {
            var rules = QuietRules();
            rules.PhotonPush = photonPush;
            var world = CreateEmpty(rules);
            world.AddEntropySource(450, 450);
            var dot = Spawn(world, Genome((dotType, 0, 0)), 456, 450).Slots[1]!;
            dot.PositionX = 456; dot.PositionY = 450;
            AdvanceSeconds(world, 20);
            return MathF.Sqrt(MathF.Pow(dot.PositionX - 450, 2) + MathF.Pow(dot.PositionY - 450, 2));
        }
        float leafPushed = DistanceAfter(EvolutionDotType.Leaf, 0.8f);
        float leafAlone = DistanceAfter(EvolutionDotType.Leaf, 0);
        Assert.That(leafPushed, Is.GreaterThan(leafAlone + 3), "a leaf drifts away from the source");
        foreach (var dotType in new[] { EvolutionDotType.Armor, EvolutionDotType.Wood, EvolutionDotType.Mouth, EvolutionDotType.Fat })
            Assert.That(DistanceAfter(dotType, 0.8f), Is.EqualTo(DistanceAfter(dotType, 0)).Within(0.01), $"{dotType} feels nothing");
    }

    [Test]
    public void ASourceCanBePlacedAndTakenAwayAndThereIsALimit()
    {
        var rules = QuietRules();
        rules.MaximumEntropySourceCount = 2;
        var world = CreateEmpty(rules);
        world.AddEntropySource(10, 10);
        world.AddEntropySource(500, 500);
        Assert.Throws<InvalidOperationException>(() => world.AddEntropySource(20, 20));
        Assert.That(world.RemoveEntropySourceNear(505, 505, 25), Is.True);
        Assert.That(world.RemoveEntropySourceNear(505, 505, 25), Is.False);
        Assert.That(world.EntropySourceCount, Is.EqualTo(1));
    }

    // ---------------------------------------------------------------- senses

    [Test]
    public void ARadarTellsOwnBodyKinStrangersAndFoodApart()
    {
        var world = CreateEmpty();
        var observerGenome = Genome((EvolutionDotType.Brain, 0, 0), (EvolutionDotType.Radar, 0, 2), (EvolutionDotType.Motion, 0, 4), (EvolutionDotType.Wood, 0, 3));
        var observer = Spawn(world, observerGenome, 300, 300);
        var kin = Spawn(world, observerGenome.Clone(), 306, 300);
        var stranger = Spawn(world, Genome((EvolutionDotType.Armor, 0, 0)), 300, 306);
        world.DropFood(294, 300, 1);
        foreach (var organism in new[] { observer, kin, stranger })
            organism.Energy = organism.EnergyCapacity;
        Assert.That(kin.SpeciesId, Is.EqualTo(observer.SpeciesId));
        Assert.That(stranger.SpeciesId, Is.Not.EqualTo(observer.SpeciesId));

        Advance(world, 3);

        var brain = observer.Brain;
        int radarNode = 2;
        float SumOfClass(EvolutionSenseClass senseClass) =>
            Enumerable.Range(0, world.Rules.RadarSectorCount).Sum(sector => brain.GetActivation(brain.InputIndexOf(radarNode, sector * EvolutionChannels.ClassCount + (int)senseClass)));
        Assert.That(SumOfClass(EvolutionSenseClass.OwnBody), Is.GreaterThan(0), "its own body");
        Assert.That(SumOfClass(EvolutionSenseClass.Kin), Is.GreaterThan(0), "a kin body");
        Assert.That(SumOfClass(EvolutionSenseClass.OtherKind), Is.GreaterThan(0), "another kind");
        Assert.That(SumOfClass(EvolutionSenseClass.Food), Is.GreaterThan(0), "loose food");
    }

    [Test]
    public void ARadarOnlySeesTenRadiiAway()
    {
        var world = CreateEmpty();
        var observer = Spawn(world, Genome((EvolutionDotType.Brain, 0, 0), (EvolutionDotType.Radar, 0, 2), (EvolutionDotType.Motion, 0, 4)), 300, 300);
        Spawn(world, Genome((EvolutionDotType.Armor, 0, 0)), 300, 330); // 30 units away: outside
        observer.Energy = observer.EnergyCapacity;
        Advance(world, 3);
        var brain = observer.Brain;
        float strangerSignal = 0;
        for (int sector = 0; sector < world.Rules.RadarSectorCount; sector++)
            strangerSignal += brain.GetActivation(brain.InputIndexOf(2, sector * EvolutionChannels.ClassCount + (int)EvolutionSenseClass.OtherKind));
        Assert.That(strangerSignal, Is.EqualTo(0));
        Assert.That(world.Rules.RadarRangeInRadii, Is.EqualTo(10));
    }

    [Test]
    public void ATouchSenseFiresOnContactWithAnotherDotButNotWithItsOwnBondedNeighbours()
    {
        var world = CreateEmpty();
        var sensorGenome = Genome((EvolutionDotType.Brain, 0, 0), (EvolutionDotType.TouchSensor, 0, 2), (EvolutionDotType.Motion, 0, 4));
        var sensor = Spawn(world, sensorGenome, 300, 300);
        sensor.Energy = sensor.EnergyCapacity;
        var touch = First(sensor, EvolutionDotType.TouchSensor);
        Advance(world, 3);
        var brain = sensor.Brain;
        float Signal(EvolutionSenseClass senseClass) => brain.GetActivation(brain.InputIndexOf(2, (int)senseClass));
        Assert.That(Signal(EvolutionSenseClass.OtherKind), Is.EqualTo(0), "nothing touches it yet, and its bonded neighbours do not count");

        var stranger = Spawn(world, StrangerGenome(EvolutionDotType.Wood), 700, 700);
        for (int tickIndex = 0; tickIndex < 3; tickIndex++)
        {
            stranger.Core.PositionX = touch.PositionX + touch.Radius + stranger.Core.Radius + 0.05f;
            stranger.Core.PositionY = touch.PositionY;
            world.AdvanceOneTick(SecondsPerTick);
        }
        Assert.That(Signal(EvolutionSenseClass.OtherKind), Is.EqualTo(1));
    }

    [Test]
    public void WithoutABrainTheMotionDotPushesAtRandomAndMovingCostsEnergy()
    {
        var world = CreateEmpty();
        var wanderer = Spawn(world, Genome((EvolutionDotType.Motion, 0, 0), (EvolutionDotType.Motor, 0, 3)), 450, 450);
        var still = Spawn(world, Genome((EvolutionDotType.Wood, 0, 0), (EvolutionDotType.Wood, 0, 3)), 150, 150);
        wanderer.Energy = still.Energy = 2;
        float startX = wanderer.Core.PositionX, startY = wanderer.Core.PositionY;
        AdvanceSeconds(world, 20);
        double moved = Math.Sqrt(Math.Pow(wanderer.Core.PositionX - startX, 2) + Math.Pow(wanderer.Core.PositionY - startY, 2));
        Assert.That(moved, Is.GreaterThan(1));
        Assert.That(wanderer.Energy, Is.LessThan(still.Energy), "moving takes energy");
    }

    [Test]
    public void ABrainWithoutEnergyStopsWorking()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.Brain, 0, 0), (EvolutionDotType.Motion, 0, 2)));
        organism.Energy = organism.EnergyCapacity;
        Advance(world, 1);
        Assert.That(world.DescribeOrganism(organism.Id).HasWorkingBrain, Is.True);
        organism.Energy = 0;
        Assert.That(world.DescribeOrganism(organism.Id).HasWorkingBrain, Is.False);
    }

    [Test]
    public void AHandWiredGrazerWalksToPlantsAndEatsThem()
    {
        var world = CreateEmpty(seed: 5);
        var grazer = world.SpawnSeedOrganism("grazer", 450, 450);
        for (int plantIndex = 0; plantIndex < 3; plantIndex++)
            world.SpawnSeedOrganism("plant", 450 + 9 * (float)Math.Cos(plantIndex * 2.1), 450 + 9 * (float)Math.Sin(plantIndex * 2.1) + 6);
        int dotsBefore = world.DotCount;
        float energyBefore = grazer.Energy;
        AdvanceSeconds(world, 12);
        Assert.That(world.DotCount, Is.LessThan(dotsBefore), "it ate some of the plants' dots");
        Assert.That(grazer.Energy + 12 * 0.09f, Is.GreaterThan(energyBefore), "and got energy for it");
    }
}

public class EvolutionDecayPhotonTests
{
    static EvolutionWorld WorldWithOneFadingPiece(EvolutionRules rules)
    {
        var world = EvolutionTestWorld.CreateEmpty(rules);
        world.DropFood(450, 450, 1);
        world.Dots.Single().DecaySecondsLeft = 0.01f;
        return world;
    }

    [Test]
    public void ADotThatFadesAwayGivesOffOneToThreePhotons()
    {
        var counts = new HashSet<int>();
        for (int seed = 1; seed <= 60; seed++)
        {
            var world = EvolutionTestWorld.CreateEmpty(EvolutionTestWorld.QuietRules(), seed);
            world.DropFood(450, 450, 1);
            world.Dots.Single().DecaySecondsLeft = 0.01f;
            EvolutionTestWorld.Advance(world, 1);
            Assert.That(world.DotCount, Is.EqualTo(0));
            counts.Add(world.PhotonCount);
        }
        Assert.That(counts, Is.EquivalentTo(new[] { 1, 2, 3 }));
    }

    [Test]
    public void ThePhotonsStartWhereTheDotWasAndFlyOut()
    {
        var world = WorldWithOneFadingPiece(EvolutionTestWorld.QuietRules());
        float startX = world.Dots.Single().PositionX;
        float startY = world.Dots.Single().PositionY;
        EvolutionTestWorld.Advance(world, 1);
        Assert.That(world.PhotonCount, Is.InRange(1, 3));
        for (int photonIndex = 0; photonIndex < world.PhotonCount; photonIndex++)
            Assert.That(Math.Sqrt(Math.Pow(world.PhotonPositionsX[photonIndex] - startX, 2) + Math.Pow(world.PhotonPositionsY[photonIndex] - startY, 2)), Is.LessThan(1.5)); // one tick of flight at most
    }

    [Test]
    public void TheRuleSetsTheRange()
    {
        var rules = EvolutionTestWorld.QuietRules();
        rules.DecayPhotonsMinimum = 5;
        rules.DecayPhotonsMaximum = 5;
        var world = WorldWithOneFadingPiece(rules);
        EvolutionTestWorld.Advance(world, 1);
        Assert.That(world.PhotonCount, Is.EqualTo(5));

        rules = EvolutionTestWorld.QuietRules();
        rules.DecayPhotonsMinimum = 0;
        rules.DecayPhotonsMaximum = 0;
        world = WorldWithOneFadingPiece(rules);
        EvolutionTestWorld.Advance(world, 1);
        Assert.That(world.PhotonCount, Is.EqualTo(0));
    }

    [Test]
    public void AtThePhotonLimitNothingIsAdded()
    {
        var rules = EvolutionTestWorld.QuietRules();
        rules.MaximumPhotonCount = 0;
        var world = WorldWithOneFadingPiece(rules);
        EvolutionTestWorld.Advance(world, 1);
        Assert.That(world.PhotonCount, Is.EqualTo(0));
    }

    [Test]
    public void FoodThatIsEatenGivesOffNoLight()
    {
        var world = EvolutionTestWorld.CreateEmpty(EvolutionTestWorld.QuietRules());
        world.DropFood(450, 450, 1);
        world.Dots.Single().DecaySecondsLeft = 1000; // does not fade by itself
        world.Smite(450, 450, 20); // destroyed by something else
        EvolutionTestWorld.Advance(world, 2);
        Assert.That(world.DotCount, Is.EqualTo(0));
        Assert.That(world.PhotonCount, Is.EqualTo(0));
    }

    [Test]
    public void BackwardsRangesAreRefusedWhenTheRulesLoad()
    {
        var rules = new EvolutionRules { DecayPhotonsMinimum = 4, DecayPhotonsMaximum = 2 };
        Assert.That(EvolutionRulesService.FindProblems(rules), Has.Some.Contain("decayPhotons"));
        Assert.That(EvolutionRulesService.FindProblems(new EvolutionRules()), Is.Empty);
    }

    [Test]
    public void TheWorldStaysDeterministicPerSeed()
    {
        string RunHash(int seed)
        {
            var world = new EvolutionWorld(new EvolutionRules(), seed);
            EvolutionTestWorld.Advance(world, 600);
            return world.StateHash().ToString();
        }
        string first = RunHash(3);
        string second = RunHash(3);
        Assert.That(second, Is.EqualTo(first));
    }
}
