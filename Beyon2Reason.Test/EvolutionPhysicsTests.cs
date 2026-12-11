using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EvolutionTestWorld;

namespace Beyon2Reason.Test;

public class EvolutionPhysicsTests
{
    [Test]
    public void DotsStartWithTheDefaultsOfTheBrief()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.Armor, 0, 1), (EvolutionDotType.Wood, 0, 2), (EvolutionDotType.Mouth, 0, 3)));
        var core = organism.Core;
        Assert.That((core.Health, core.Weight, core.Radius), Is.EqualTo((1f, 1f, 1f)));
        Assert.That(First(organism, EvolutionDotType.Mouth).Health, Is.EqualTo(1));
        Assert.That(First(organism, EvolutionDotType.Armor).MaximumHealth, Is.EqualTo(3));
        Assert.That(First(organism, EvolutionDotType.Wood).MaximumHealth, Is.EqualTo(2));
    }

    [Test]
    public void AngularMomentumFollowsTheWeightAndSizeOfTheDot()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.Armor, 0, 1)));
        Assert.That(organism.Core.MomentOfInertia, Is.EqualTo(0.5f).Within(1e-6)); // a disc: ½ m r²
        Assert.That(First(organism, EvolutionDotType.Armor).MomentOfInertia, Is.EqualTo(0.75f).Within(1e-6)); // heavier: 1.5
    }

    [Test]
    public void AirDragSlowsADotDown()
    {
        var world = CreateEmpty();
        var core = Spawn(world, Genome()).Core;
        core.VelocityX = 20;
        AdvanceSeconds(world, 1);
        Assert.That(core.VelocityX, Is.LessThan(5).And.GreaterThan(0));
    }

    [Test]
    public void AHeavierDotIsSlowedMoreSlowlyByTheSameDrag()
    {
        var heavyRules = QuietRules();
        heavyRules.DotTypes[EvolutionDotType.Core].Weight = 4;
        var heavyWorld = CreateEmpty(heavyRules);
        var heavy = Spawn(heavyWorld, Genome()).Core;
        var lightWorld = CreateEmpty();
        var light = Spawn(lightWorld, Genome()).Core;
        light.VelocityX = heavy.VelocityX = 20;
        AdvanceSeconds(lightWorld, 0.5f);
        AdvanceSeconds(heavyWorld, 0.5f);
        Assert.That(heavy.VelocityX, Is.GreaterThan(light.VelocityX * 1.5f));
    }

    [Test]
    public void DotsStayInsideTheWorld()
    {
        var world = CreateEmpty();
        var core = Spawn(world, Genome(), 5, 5).Core;
        core.VelocityX = -50;
        core.VelocityY = -50;
        AdvanceSeconds(world, 2);
        Assert.That(core.PositionX, Is.InRange(core.Radius, world.Rules.WorldWidth));
        Assert.That(core.PositionY, Is.InRange(core.Radius, world.Rules.WorldHeight));
    }

    [Test]
    public void SoftBondsHoldABodyTogetherForAMinute()
    {
        var world = CreateEmpty();
        var organism = world.SpawnSeedOrganism("grazer", 450, 450);
        AdvanceSeconds(world, 30);
        foreach (var dot in organism.Slots.Where(slot => slot != null))
            Assert.That(Math.Sqrt(Math.Pow(dot!.PositionX - organism.Core.PositionX, 2) + Math.Pow(dot.PositionY - organism.Core.PositionY, 2)),
                Is.LessThan(12), dot!.DotType.ToString());
    }

    [Test]
    public void RigidBondsStretchLessThanSoftOnes()
    {
        float StretchAfterAKick(bool isRigid)
        {
            var rules = QuietRules();
            rules.DotTypes[EvolutionDotType.Mouth].IsRigid = isRigid;
            var world = CreateEmpty(rules);
            var organism = Spawn(world, Genome((EvolutionDotType.Mouth, 0, 0)), 450, 450);
            var child = First(organism, EvolutionDotType.Mouth);
            child.VelocityX = 12;
            child.VelocityY = 12;
            float largest = 0;
            for (int tickIndex = 0; tickIndex < 15; tickIndex++)
            {
                world.AdvanceOneTick(SecondsPerTick);
                float restDistance = (organism.Core.Radius + child.Radius) * 1.05f;
                float distance = MathF.Sqrt(MathF.Pow(child.PositionX - organism.Core.PositionX, 2) + MathF.Pow(child.PositionY - organism.Core.PositionY, 2));
                largest = Math.Max(largest, Math.Abs(distance - restDistance));
            }
            return largest;
        }
        Assert.That(StretchAfterAKick(isRigid: true), Is.LessThan(StretchAfterAKick(isRigid: false)));
    }

    [Test]
    public void OverlappingDotsOfDifferentOrganismsPushApart()
    {
        var world = CreateEmpty();
        var first = Spawn(world, Genome(), 300, 300).Core;
        var second = Spawn(world, Genome(), 300.5f, 300).Core;
        AdvanceSeconds(world, 1);
        double distance = Math.Sqrt(Math.Pow(first.PositionX - second.PositionX, 2) + Math.Pow(first.PositionY - second.PositionY, 2));
        Assert.That(distance, Is.GreaterThan(1.7));
    }

    [Test]
    public void AMotionDotPushesAlongItsFacing()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.Motion, 0, 0)), 450, 450);
        var motion = First(organism, EvolutionDotType.Motion);
        organism.Energy = organism.EnergyCapacity;
        motion.ThrustX = 1;
        float startX = organism.Core.PositionX, startY = organism.Core.PositionY;
        // no brain: the dot would pick random actions, so give it a brain-less fixed command by making it think it just chose (timer far away)
        motion.RandomActionTimer = 1000;
        motion.RandomThrustX = 1;
        motion.RandomThrustY = 0;
        AdvanceSeconds(world, 2);
        double along = (organism.Core.PositionX - startX) * Math.Cos(motion.Angle) + (organism.Core.PositionY - startY) * Math.Sin(motion.Angle);
        Assert.That(along, Is.GreaterThan(1));
    }

    [Test]
    public void AMotorDotTurnsTheDotsAttachedToIt()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, Genome((EvolutionDotType.Motor, 0, 0), (EvolutionDotType.Wood, 1, 0)), 450, 450);
        var motor = First(organism, EvolutionDotType.Motor);
        var wood = First(organism, EvolutionDotType.Wood);
        organism.Energy = organism.EnergyCapacity;
        motor.RandomActionTimer = 1000;
        motor.RandomTorque = 1;
        float startAngle = wood.Angle;
        AdvanceSeconds(world, 0.7f);
        Assert.That(Math.Abs(EvolutionGenomeComparer.WrapAngle(wood.Angle - startAngle)), Is.GreaterThan(0.05));
    }
}
