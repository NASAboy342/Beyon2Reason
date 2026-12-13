using Beyon2Reason.Enums;

namespace Beyon2Reason.Services;

public partial class EvolutionWorld
{
    /// <summary>What a sensing dot makes of a dot it perceives: its own body, a relative (same kind), a stranger, or food (nobody's).</summary>
    EvolutionSenseClass ClassifyForSensing(EvolutionOrganism viewer, EvolutionDot seen)
    {
        if (seen.Organism is null)
            return EvolutionSenseClass.Food;
        if (seen.Organism == viewer)
            return EvolutionSenseClass.OwnBody;
        return seen.Organism.SpeciesId == viewer.SpeciesId ? EvolutionSenseClass.Kin : EvolutionSenseClass.OtherKind;
    }

    /// <summary>
    /// An organism with a working brain (a live brain dot and energy) thinks every few ticks: the sensing dots fill the inputs,
    /// the network runs, the outputs become thrust and torque. Without one, motion and motor dots act at random.
    /// </summary>
    void UpdateBrainsAndRandomActions(float deltaSeconds, bool isThinkingTick)
    {
        // thinking only reads the world and writes to the organism's own brain and dots, so organisms think in parallel;
        // acting at random draws from the one shared random generator, so that stays in order on this thread
        var thinkers = new List<EvolutionOrganism>();
        foreach (EvolutionOrganism organism in organisms)
        {
            if (!organism.IsAlive)
                continue;

            if (HasWorkingBrain(organism))
            {
                if (isThinkingTick)
                    thinkers.Add(organism);
            }
            else
            {
                ActAtRandom(organism, deltaSeconds);
            }
        }

        // a brain with radars costs far more than one dot, so even a few dozen thinkers are worth sharing out
        RunInRanges(thinkers.Count, (start, end) =>
        {
            for (int thinkerIndex = start; thinkerIndex < end; thinkerIndex++)
                ThinkWithBrain(thinkers[thinkerIndex]);
        }, minimumItems: 64, smallestRange: 8);
    }

    bool HasWorkingBrain(EvolutionOrganism organism)
    {
        if (organism.Energy <= 0 || organism.Brain.OutputCount == 0)
            return false;
        for (int nodeIndex = 0; nodeIndex < organism.Slots.Length; nodeIndex++)
            if (organism.Slots[nodeIndex] is { DotType: EvolutionDotType.Brain })
                return true;
        return false;
    }

    void ThinkWithBrain(EvolutionOrganism organism)
    {
        EvolutionBrain brain = organism.Brain;
        for (int inputIndex = 0; inputIndex < brain.InputCount; inputIndex++)
            brain.SetInput(inputIndex, 0);

        for (int nodeIndex = 0; nodeIndex < organism.Slots.Length; nodeIndex++)
        {
            EvolutionDot? dot = organism.Slots[nodeIndex];
            if (dot is null)
                continue;
            switch (dot.DotType)
            {
                case EvolutionDotType.Core:
                    brain.SetInput(brain.InputIndexOf(nodeIndex, EvolutionChannels.CoreBiasChannel), 1);
                    brain.SetInput(brain.InputIndexOf(nodeIndex, EvolutionChannels.CoreEnergyChannel), organism.Energy / organism.EnergyCapacity);
                    break;
                case EvolutionDotType.Radar:
                    SenseWithRadar(organism, dot, nodeIndex);
                    break;
                case EvolutionDotType.TouchSensor:
                    SenseByTouch(organism, dot, nodeIndex);
                    break;
            }
        }

        brain.Think();

        for (int nodeIndex = 0; nodeIndex < organism.Slots.Length; nodeIndex++)
        {
            EvolutionDot? dot = organism.Slots[nodeIndex];
            if (dot is null)
                continue;
            if (dot.DotType == EvolutionDotType.Motion)
            {
                dot.ThrustX = brain.GetActivation(brain.OutputIndexOf(nodeIndex, 0));
                dot.ThrustY = brain.GetActivation(brain.OutputIndexOf(nodeIndex, 1));
            }
            else if (dot.DotType == EvolutionDotType.Motor)
            {
                dot.TorqueCommand = brain.GetActivation(brain.OutputIndexOf(nodeIndex, 0));
            }
        }
    }

    /// <summary>
    /// The radar tells, for each sector around it (measured from its own facing) and each class, how close the nearest such dot is:
    /// 1 right next to it, 0 at the edge of the range (ten times its radius) or nothing there. Its own body is included.
    /// </summary>
    void SenseWithRadar(EvolutionOrganism organism, EvolutionDot radar, int nodeIndex)
    {
        float range = rules.RadarRangeInRadii * radar.Radius;
        float sectorWidth = 2 * MathF.PI / rules.RadarSectorCount;
        int firstInput = organism.Brain.InputIndexOf(nodeIndex, 0);
        EvolutionBrain brain = organism.Brain;

        ForEachDotNear(radar.PositionX, radar.PositionY, range, radar, seen =>
        {
            float offsetX = seen.PositionX - radar.PositionX;
            float offsetY = seen.PositionY - radar.PositionY;
            float distance = MathF.Sqrt(offsetX * offsetX + offsetY * offsetY);
            if (distance > range)
                return;
            float relativeAngle = MathF.Atan2(offsetY, offsetX) - radar.Angle;
            relativeAngle -= 2 * MathF.PI * MathF.Floor(relativeAngle / (2 * MathF.PI));
            int sector = Math.Min(rules.RadarSectorCount - 1, (int)(relativeAngle / sectorWidth));
            int inputIndex = firstInput + sector * EvolutionChannels.ClassCount + (int)ClassifyForSensing(organism, seen);
            float closeness = 1 - distance / range;
            if (closeness > ReadInput(brain, inputIndex))
                brain.SetInput(inputIndex, closeness);
        });
    }

    /// <summary>A touch dot reports, per class, whether it is pressed against a dot. Dots it is bonded to do not count.</summary>
    void SenseByTouch(EvolutionOrganism organism, EvolutionDot touch, int nodeIndex)
    {
        int firstInput = organism.Brain.InputIndexOf(nodeIndex, 0);
        EvolutionBrain brain = organism.Brain;
        ForEachDotNear(touch.PositionX, touch.PositionY, touch.Radius + 2, touch, seen =>
        {
            if (seen.Parent == touch || touch.Parent == seen)
                return;
            float touchDistance = touch.Radius + seen.Radius + 0.15f;
            if (Square(seen.PositionX - touch.PositionX) + Square(seen.PositionY - touch.PositionY) > touchDistance * touchDistance)
                return;
            brain.SetInput(firstInput + (int)ClassifyForSensing(organism, seen), 1);
        });
    }

    static float ReadInput(EvolutionBrain brain, int inputIndex) => brain.GetActivation(inputIndex);

    /// <summary>
    /// No brain: a motion dot pushes in a random direction for a while or idles, a motor dot twists left or right or idles,
    /// and then chance picks again.
    /// </summary>
    void ActAtRandom(EvolutionOrganism organism, float deltaSeconds)
    {
        foreach (EvolutionDot? dot in organism.Slots)
        {
            if (dot is null || (dot.DotType != EvolutionDotType.Motion && dot.DotType != EvolutionDotType.Motor))
                continue;

            dot.RandomActionTimer -= deltaSeconds;
            if (dot.RandomActionTimer <= 0)
            {
                dot.RandomActionTimer = rules.RandomActionChangeSeconds * (0.5f + (float)random.NextDouble());
                bool idles = random.NextDouble() < rules.RandomIdleChance;
                float direction = (float)(random.NextDouble() * 2 * Math.PI);
                float strength = idles ? 0 : 0.3f + 0.7f * (float)random.NextDouble();
                dot.RandomThrustX = MathF.Cos(direction) * strength;
                dot.RandomThrustY = MathF.Sin(direction) * strength;
                dot.RandomTorque = idles ? 0 : (float)(random.NextDouble() * 2 - 1);
            }
            dot.ThrustX = dot.RandomThrustX;
            dot.ThrustY = dot.RandomThrustY;
            dot.TorqueCommand = dot.RandomTorque;
        }
    }

    /// <summary>Moving costs energy by how hard the dot pushes. When the pool cannot pay, the push is weaker (and nothing when it is empty).</summary>
    void ApplyActuatorEnergyCosts(float deltaSeconds)
    {
        foreach (EvolutionOrganism organism in organisms)
        {
            if (!organism.IsAlive)
                continue;

            float wanted = 0;
            foreach (EvolutionDot? dot in organism.Slots)
            {
                if (dot is null)
                    continue;
                if (dot.DotType == EvolutionDotType.Motion)
                    wanted += Math.Min(1, MathF.Sqrt(dot.ThrustX * dot.ThrustX + dot.ThrustY * dot.ThrustY)) * rules.ThrustEnergyPerSecond * deltaSeconds;
                else if (dot.DotType == EvolutionDotType.Motor)
                    wanted += MathF.Abs(dot.TorqueCommand) * rules.TorqueEnergyPerSecond * deltaSeconds;
            }

            float allowed = wanted <= 0 ? 1 : Math.Min(1, organism.Energy / wanted);
            organism.Energy -= wanted * allowed;

            foreach (EvolutionDot? dot in organism.Slots)
            {
                if (dot is null)
                    continue;
                float magnitude = dot.DotType == EvolutionDotType.Motion ? MathF.Sqrt(dot.ThrustX * dot.ThrustX + dot.ThrustY * dot.ThrustY) : 0;
                float limit = magnitude > 1 ? 1 / magnitude : 1;
                dot.AppliedThrustX = dot.ThrustX * limit * allowed;
                dot.AppliedThrustY = dot.ThrustY * limit * allowed;
                dot.AppliedTorque = Math.Clamp(dot.TorqueCommand, -1, 1) * allowed;
            }
        }
    }

    /// <summary>
    /// A mouth destroys what it touches, one health point per bite, and the organism gets the energy that part of the dot was worth.
    /// It never bites its own body or its own kind; loose food (fat, corpses) is always fair.
    /// </summary>
    void MouthsBite(float deltaSeconds)
    {
        foreach (EvolutionOrganism organism in organisms)
        {
            if (!organism.IsAlive)
                continue;

            foreach (EvolutionDot? mouth in organism.Slots)
            {
                if (mouth is not { DotType: EvolutionDotType.Mouth })
                    continue;
                mouth.BiteCooldown -= deltaSeconds;
                if (mouth.BiteCooldown > 0)
                    continue;

                EvolutionDot? victim = FindVictim(organism, mouth);
                if (victim is null)
                    continue;

                mouth.BiteCooldown = rules.MouthBiteCooldownSeconds;
                float damage = Math.Min(rules.MouthBiteDamage, victim.Health);
                victim.Health -= damage;
                victim.LastDamageSeconds = seconds;
                AddEnergy(organism, victim.NutritionValue * damage / victim.MaximumHealth);
                if (victim.Health <= 0)
                    victim.IsDestroyed = true;
            }
        }
    }

    EvolutionDot? FindVictim(EvolutionOrganism organism, EvolutionDot mouth)
    {
        EvolutionDot? nearest = null;
        float nearestDistanceSquared = float.MaxValue;
        ForEachDotNear(mouth.PositionX, mouth.PositionY, mouth.Radius + 3, mouth, other =>
        {
            if (other.Organism == organism || other.Health <= 0)
                return;
            if (other.Organism is not null && other.Organism.SpeciesId == organism.SpeciesId)
                return; // its own kind is not food
            float reach = mouth.Radius + other.Radius + 0.3f;
            float distanceSquared = Square(other.PositionX - mouth.PositionX) + Square(other.PositionY - mouth.PositionY);
            if (distanceSquared > reach * reach || distanceSquared >= nearestDistanceSquared)
                return;
            nearestDistanceSquared = distanceSquared;
            nearest = other;
        });
        return nearest;
    }
}
