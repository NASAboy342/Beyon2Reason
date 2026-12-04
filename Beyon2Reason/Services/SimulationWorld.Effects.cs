using System.Buffers.Binary;
using Beyon2Reason.Helper;

namespace Beyon2Reason.Services;

/// <summary>
/// What the player needs to SEE of the fighting and the building, as a small binary frame next to the snapshot (see <see cref="EffectsLayout"/>):
/// the projectiles in flight, the events of this tick (muzzle flashes, impacts, deaths) and the build beams (a builder working on a site).
/// It is switched on by the service for a game (<see cref="RecordEffects"/>); with it off nothing is collected, so the tests and the
/// benchmarks of the wandering world do not pay for it. With fog the frame shows only what the viewer's team can see. Everything is capped
/// per frame (a cosmetic frame must never become the bottleneck at 200 000 units); the simulation itself does not depend on it.
/// </summary>
public sealed partial class SimulationWorld
{
    struct EffectRecord
    {
        public float X;
        public float Y;
        public float A;
        public float B;
        public uint Meta;
    }

    readonly List<EffectRecord> _effectEvents = new();

    /// <summary>When true, events are collected and <see cref="WriteEffectsFrame"/> has something to write.</summary>
    public bool RecordEffects { get; set; }

    void ClearEffectEvents() => _effectEvents.Clear();

    void RecordEffectEvent(uint kind, int team, int unitTypeIndex, float positionX, float positionY, float valueA, float valueB)
    {
        if (!RecordEffects || _effectEvents.Count >= EffectsLayout.MaximumEventsPerFrame)
            return;
        _effectEvents.Add(new EffectRecord
        {
            X = positionX,
            Y = positionY,
            A = valueA,
            B = valueB,
            Meta = (uint)team | (kind << EffectsLayout.KindShift) | ((uint)unitTypeIndex << EffectsLayout.UnitTypeShift),
        });
    }

    /// <summary>A shot leaves the shooter: the flash points toward the target.</summary>
    void RecordMuzzleFlash(int shooterIndex, int targetIndex)
    {
        float offsetX = _positionX[targetIndex] - _positionX[shooterIndex];
        float offsetY = _positionY[targetIndex] - _positionY[shooterIndex];
        float distance = MathF.Sqrt(offsetX * offsetX + offsetY * offsetY);
        if (distance < 0.001f)
            return;
        RecordEffectEvent(EffectsLayout.MuzzleFlash, _team[shooterIndex], _unitTypeIndex[shooterIndex], _positionX[shooterIndex], _positionY[shooterIndex], offsetX / distance, offsetY / distance);
    }

    /// <summary>A projectile arrives: A is the splash radius (0 for a single target), B the damage.</summary>
    void RecordImpact(Projectile projectile) =>
        RecordEffectEvent(EffectsLayout.Impact, projectile.Team, projectile.ShooterTypeIndex, projectile.AimX, projectile.AimY, projectile.SplashRadius, projectile.Damage);

    /// <summary>A unit dies: A is its radius, B is 1 for a structure and 0 for a mobile unit.</summary>
    void RecordDeath(int unitIndex, Models.UnitDefinition unitDefinition) =>
        RecordEffectEvent(EffectsLayout.Death, _team[unitIndex], _unitTypeIndex[unitIndex], _positionX[unitIndex], _positionY[unitIndex],
            unitDefinition.Radius, unitDefinition.Speed <= 0 ? 1f : 0f);

    bool EffectIsVisibleToTheViewer(float positionX, float positionY, int team)
    {
        if (_visibilityMap is null || team == _fogViewerTeam)
            return true;
        return _visibilityMap.StateAt(_fogViewerTeam, positionX, positionY) == VisibilityMap.Visible;
    }

    /// <summary>
    /// Builds the frame for the projectiles now in flight, this tick's events and the build beams. Returns an empty-but-valid frame when
    /// effects are off. Tick thread only (it reads the world).
    /// </summary>
    public byte[] WriteEffectsFrame()
    {
        var projectileRecords = new List<EffectRecord>();
        if (RecordEffects)
        {
            for (int projectileIndex = 0; projectileIndex < _projectileCount && projectileRecords.Count < EffectsLayout.MaximumProjectilesPerFrame; projectileIndex++)
            {
                var projectile = _projectiles[projectileIndex];
                if (!EffectIsVisibleToTheViewer(projectile.PositionX, projectile.PositionY, projectile.Team))
                    continue;

                float offsetX = projectile.AimX - projectile.PositionX;
                float offsetY = projectile.AimY - projectile.PositionY;
                float distance = MathF.Sqrt(offsetX * offsetX + offsetY * offsetY);
                float directionX = distance > 0.001f ? offsetX / distance : 0f;
                float directionY = distance > 0.001f ? offsetY / distance : 0f;
                projectileRecords.Add(new EffectRecord
                {
                    X = projectile.PositionX,
                    Y = projectile.PositionY,
                    A = directionX * projectile.Speed,
                    B = directionY * projectile.Speed,
                    Meta = (uint)projectile.Team | (projectile.SplashRadius > 0f ? EffectsLayout.SplashFlag : 0u) | ((uint)projectile.ShooterTypeIndex << EffectsLayout.UnitTypeShift),
                });
            }
        }

        var eventRecords = _effectEvents.Where(record => EffectIsVisibleToTheViewer(record.X, record.Y, (int)(record.Meta & 0xFF))).ToList();
        var beamRecords = CollectBuildBeams();

        var frame = new byte[EffectsLayout.HeaderBytes
            + (projectileRecords.Count + eventRecords.Count + beamRecords.Count) * EffectsLayout.RecordBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(0), EffectsLayout.Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(4), (uint)TickNumber);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(8), (uint)projectileRecords.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(12), (uint)eventRecords.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(16), (uint)beamRecords.Count);

        int offset = EffectsLayout.HeaderBytes;
        foreach (var record in projectileRecords.Concat(eventRecords).Concat(beamRecords))
        {
            BinaryPrimitives.WriteSingleLittleEndian(frame.AsSpan(offset), record.X);
            BinaryPrimitives.WriteSingleLittleEndian(frame.AsSpan(offset + 4), record.Y);
            BinaryPrimitives.WriteSingleLittleEndian(frame.AsSpan(offset + 8), record.A);
            BinaryPrimitives.WriteSingleLittleEndian(frame.AsSpan(offset + 12), record.B);
            BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(offset + 16), record.Meta);
            offset += EffectsLayout.RecordBytes;
        }
        return frame;
    }

    /// <summary>A builder (or nano turret) that is in reach of its site and working on it: from the builder to the site.</summary>
    List<EffectRecord> CollectBuildBeams()
    {
        var beams = new List<EffectRecord>();
        if (!RecordEffects)
            return beams;

        foreach (int builderIndex in _activeBuilders)
        {
            if (beams.Count >= EffectsLayout.MaximumBeamsPerFrame)
                break;
            int siteIndex = _buildTarget[builderIndex];
            if (_isAlive[builderIndex] == 0 || !IsAlive(siteIndex) || _buildProgress[siteIndex] >= 1f || !IsWithinBuildRange(builderIndex, siteIndex))
                continue;
            if (!EffectIsVisibleToTheViewer(_positionX[siteIndex], _positionY[siteIndex], _team[builderIndex]))
                continue;

            beams.Add(new EffectRecord
            {
                X = _positionX[builderIndex],
                Y = _positionY[builderIndex],
                A = _positionX[siteIndex],
                B = _positionY[siteIndex],
                Meta = (uint)_team[builderIndex] | ((uint)_unitTypeIndex[builderIndex] << EffectsLayout.UnitTypeShift),
            });
        }
        return beams;
    }
}
