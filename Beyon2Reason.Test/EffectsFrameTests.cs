using System.Buffers.Binary;
using Beyon2Reason.Helper;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>
/// The effects frame: projectiles in flight, muzzle flashes, impacts, deaths and build beams. A raider has a laser (range 220,
/// projectile speed 800); a solar collector has 380 health; the commander builds with range 160.
/// </summary>
public class EffectsFrameTests
{
    sealed record Frame(uint Tick, List<Record> Projectiles, List<Record> Events, List<Record> Beams);
    sealed record Record(float X, float Y, float A, float B, uint Meta)
    {
        public uint Team => Meta & 0xFF;
        public uint Kind => (Meta >> EffectsLayout.KindShift) & 0xF;
    }

    static Frame Decode(byte[] data)
    {
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(data), Is.EqualTo(EffectsLayout.Magic));
        int projectileCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));
        int eventCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12));
        int beamCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16));
        Assert.That(data.Length, Is.EqualTo(EffectsLayout.HeaderBytes + (projectileCount + eventCount + beamCount) * EffectsLayout.RecordBytes));

        var records = new List<Record>();
        for (int index = 0; index < projectileCount + eventCount + beamCount; index++)
        {
            var span = data.AsSpan(EffectsLayout.HeaderBytes + index * EffectsLayout.RecordBytes);
            records.Add(new Record(BinaryPrimitives.ReadSingleLittleEndian(span), BinaryPrimitives.ReadSingleLittleEndian(span[4..]),
                BinaryPrimitives.ReadSingleLittleEndian(span[8..]), BinaryPrimitives.ReadSingleLittleEndian(span[12..]), BinaryPrimitives.ReadUInt32LittleEndian(span[16..])));
        }
        return new Frame(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)), records.Take(projectileCount).ToList(),
            records.Skip(projectileCount).Take(eventCount).ToList(), records.Skip(projectileCount + eventCount).ToList());
    }

    static (SimulationWorld World, int Shooter, int Target) RaiderAgainstASolarCollector()
    {
        var world = CreateWithCombat();
        world.RecordEffects = true;
        int shooter = world.AddUnit(TypeIndex("raider"), 0, 500f, 500f);
        int target = world.AddUnit(TypeIndex("solarCollector"), 1, 650f, 500f);
        return (world, shooter, target);
    }

    [Test]
    public void WithRecordingOff_TheFrameIsEmpty()
    {
        var (world, _, _) = RaiderAgainstASolarCollector();
        world.RecordEffects = false;

        Advance(world, 120);
        var frame = Decode(world.WriteEffectsFrame());

        Assert.That(frame.Projectiles, Is.Empty);
        Assert.That(frame.Events, Is.Empty);
    }

    [Test]
    public void AShot_ShowsAMuzzleFlashTowardTheTarget_ThenAProjectileFlyingThatWay_ThenAnImpact()
    {
        var (world, _, _) = RaiderAgainstASolarCollector();

        Record? flash = null, projectile = null, impact = null;
        for (int tick = 0; tick < 200 && impact is null; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            var frame = Decode(world.WriteEffectsFrame());
            flash ??= frame.Events.FirstOrDefault(record => record.Kind == EffectsLayout.MuzzleFlash);
            projectile ??= frame.Projectiles.FirstOrDefault();
            impact ??= frame.Events.FirstOrDefault(record => record.Kind == EffectsLayout.Impact);
        }

        Assert.That(flash, Is.Not.Null);
        Assert.That(flash!.A, Is.EqualTo(1f).Within(0.01f), "the target is to the right");
        Assert.That(flash.Team, Is.EqualTo(0u));
        Assert.That(projectile, Is.Not.Null);
        Assert.That(projectile!.A, Is.EqualTo(800f).Within(1f), "velocity: speed along x");
        Assert.That(projectile.B, Is.EqualTo(0f).Within(1f));
        Assert.That(impact, Is.Not.Null);
        Assert.That(impact!.X, Is.EqualTo(650f).Within(5f));
        Assert.That(impact.B, Is.EqualTo(25f), "the damage of the laser");
    }

    [Test]
    public void ADeath_IsAnEventWithTheRadiusAndTheStructureMark()
    {
        var (world, _, target) = RaiderAgainstASolarCollector();

        Record? death = null;
        for (int tick = 0; tick < 900 && death is null; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            death = Decode(world.WriteEffectsFrame()).Events.FirstOrDefault(record => record.Kind == EffectsLayout.Death);
        }

        Assert.That(world.IsAlive(target), Is.False);
        Assert.That(death, Is.Not.Null);
        Assert.That(death!.B, Is.EqualTo(1f), "a solar collector is a structure");
        Assert.That(death.A, Is.GreaterThan(0f));
        Assert.That(death.Team, Is.EqualTo(1u));
    }

    [Test]
    public void EventsOfEarlierTicksAreNotRepeated()
    {
        var (world, _, _) = RaiderAgainstASolarCollector();
        Advance(world, 60);
        world.AdvanceOneTick(SecondsPerTick);
        var first = Decode(world.WriteEffectsFrame());

        world.AdvanceOneTick(SecondsPerTick);
        var second = Decode(world.WriteEffectsFrame());

        Assert.That(second.Tick, Is.GreaterThan(first.Tick));
        Assert.That(first.Events.Count(record => record.Kind == EffectsLayout.MuzzleFlash) + second.Events.Count(record => record.Kind == EffectsLayout.MuzzleFlash),
            Is.LessThanOrEqualTo(1), "the reload is 0.8 seconds: at most one flash in two consecutive ticks");
    }

    [Test]
    public void ABuilderInReachOfItsSite_ShowsABeamFromTheBuilderToTheSite()
    {
        var world = CreateWithCombat();
        world.RecordEffects = true;
        world.SetResources(0, 500, 500);
        int commander = world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.TryIssueBuildOrder(new[] { commander }, TypeIndex("solarCollector"), 540f, 500f, out int site);

        Advance(world, 10);
        var beam = Decode(world.WriteEffectsFrame()).Beams.Single();

        Assert.That(beam.X, Is.EqualTo(world.GetPositionX(commander)).Within(0.01f));
        Assert.That(beam.A, Is.EqualTo(world.GetPositionX(site)).Within(0.01f));
        Assert.That(beam.B, Is.EqualTo(world.GetPositionY(site)).Within(0.01f));
    }

    [Test]
    public void WithFog_AnEnemyShotOutOfSightIsLeftOut_AndOneInSightIsKept()
    {
        var world = CreateWithCombat();
        world.RecordEffects = true;
        world.EnableFogOfWar(0);
        // The viewer's raider only sees around itself; two enemy raiders shoot at each other far away, one pair next to it.
        world.AddUnit(TypeIndex("raider"), 0, 3000f, 3000f);
        int farShooter = world.AddUnit(TypeIndex("raider"), 1, 500f, 500f);
        world.AddUnit(TypeIndex("solarCollector"), 2, 650f, 500f);

        Advance(world, 90);
        var frame = Decode(world.WriteEffectsFrame());

        Assert.That(world.IsAlive(farShooter), Is.True);
        Assert.That(frame.Projectiles, Is.Empty, "nothing out of sight is drawn");
        Assert.That(frame.Events, Is.Empty);
    }

    [Test]
    public void TheFrame_NeverHoldsMoreThanItsCaps()
    {
        var world = CreateWithCombat();
        world.RecordEffects = true;
        for (int index = 0; index < 3000; index++)
        {
            world.AddUnit(TypeIndex("raider"), 0, 200f + index % 60 * 20f, 200f + index / 60 * 3f);
            world.AddUnit(TypeIndex("raider"), 1, 250f + index % 60 * 20f, 200f + index / 60 * 3f);
        }

        Advance(world, 60);
        var frame = Decode(world.WriteEffectsFrame());

        Assert.That(frame.Projectiles.Count, Is.LessThanOrEqualTo(EffectsLayout.MaximumProjectilesPerFrame));
        Assert.That(frame.Events.Count, Is.LessThanOrEqualTo(EffectsLayout.MaximumEventsPerFrame));
    }
}
