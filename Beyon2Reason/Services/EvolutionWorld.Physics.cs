using Beyon2Reason.Enums;

namespace Beyon2Reason.Services;

public partial class EvolutionWorld
{
    float gridCellSize;
    int gridColumns;
    int gridRows;
    int[] gridCellStart = Array.Empty<int>();
    int[] gridCellItems = Array.Empty<int>();
    int[] gridCellOfDot = Array.Empty<int>();

    void InitializeGrid()
    {
        gridCellSize = Math.Max(4, rules.RadarRangeInRadii * rules.For(EvolutionDotType.Radar).Radius);
        gridColumns = (int)MathF.Ceiling(rules.WorldWidth / gridCellSize);
        gridRows = (int)MathF.Ceiling(rules.WorldHeight / gridCellSize);
        gridCellStart = new int[gridColumns * gridRows + 1];
    }

    int GridColumn(float positionX) => Math.Clamp((int)(positionX / gridCellSize), 0, gridColumns - 1);

    int GridRow(float positionY) => Math.Clamp((int)(positionY / gridCellSize), 0, gridRows - 1);

    /// <summary>Counting sort of the dots into cells; dot indices inside a cell stay in ascending order (deterministic).</summary>
    void BuildDotGrid()
    {
        if (gridCellOfDot.Length < dots.Count)
        {
            gridCellOfDot = new int[dots.Count * 2];
            gridCellItems = new int[dots.Count * 2];
        }

        Array.Clear(gridCellStart);
        for (int dotIndex = 0; dotIndex < dots.Count; dotIndex++)
        {
            EvolutionDot dot = dots[dotIndex];
            int cell = GridRow(dot.PositionY) * gridColumns + GridColumn(dot.PositionX);
            gridCellOfDot[dotIndex] = cell;
            gridCellStart[cell + 1]++;
        }
        for (int cell = 0; cell < gridColumns * gridRows; cell++)
            gridCellStart[cell + 1] += gridCellStart[cell];

        var fill = new int[gridColumns * gridRows];
        for (int dotIndex = 0; dotIndex < dots.Count; dotIndex++)
        {
            int cell = gridCellOfDot[dotIndex];
            gridCellItems[gridCellStart[cell] + fill[cell]++] = dotIndex;
        }
        gridBuiltDotCount = dots.Count;
    }

    int gridBuiltDotCount;

    /// <summary>Calls the action for every dot (not destroyed, not the dot itself) whose cell is within the range of the point.</summary>
    void ForEachDotNear(float positionX, float positionY, float range, EvolutionDot? exceptDot, Action<EvolutionDot> action)
    {
        int firstColumn = GridColumn(positionX - range), lastColumn = GridColumn(positionX + range);
        int firstRow = GridRow(positionY - range), lastRow = GridRow(positionY + range);
        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                int cell = row * gridColumns + column;
                for (int item = gridCellStart[cell]; item < gridCellStart[cell + 1]; item++)
                {
                    EvolutionDot other = dots[gridCellItems[item]];
                    if (!other.IsDestroyed && other != exceptDot)
                        action(other);
                }
            }
        }
    }

    /// <summary>True when a disc at the point would overlap no dot (used to find room for fat and new leaves).</summary>
    bool IsSpaceFree(float positionX, float positionY, float radius)
    {
        if (positionX < radius || positionY < radius || positionX > rules.WorldWidth - radius || positionY > rules.WorldHeight - radius)
            return false;
        bool isFree = true;
        ForEachDotNear(positionX, positionY, radius + 2, null, other =>
        {
            if (Square(other.PositionX - positionX) + Square(other.PositionY - positionY) < Square(other.Radius + radius) * 0.9f)
                isFree = false;
        });
        return isFree;
    }

    void StepPhysics(float stepSeconds)
    {
        foreach (EvolutionDot dot in dots)
        {
            dot.ForceX = dot.ForceY = dot.Torque = 0;
        }

        AddBondForces();
        AddCollisionForces();
        AddActuatorForces();
        Integrate(stepSeconds);
    }

    /// <summary>
    /// A bond is a soft spring toward the place where the child belongs (a distance from the parent, in the direction of the parent's facing
    /// plus the gene's angle), with damping, and a second spring that turns the child to face as the gene says. The reaction acts on the parent,
    /// including a torque, so pushing one dot can turn the whole body.
    /// </summary>
    void AddBondForces()
    {
        foreach (EvolutionDot child in dots)
        {
            EvolutionDot? parent = child.Parent;
            if (child.IsDestroyed || parent is null || parent.IsDestroyed)
                continue;

            bool isRigid = rules.For(child.DotType).IsRigid || rules.For(parent.DotType).IsRigid;
            float stiffness = isRigid ? rules.RigidBondStiffness : rules.SoftBondStiffness;
            float restDistance = BondRestDistance(parent, child);
            float direction = parent.Angle + child.RestAngle;
            float targetX = parent.PositionX + MathF.Cos(direction) * restDistance;
            float targetY = parent.PositionY + MathF.Sin(direction) * restDistance;

            float reducedWeight = child.Weight * parent.Weight / (child.Weight + parent.Weight);
            float damping = 2 * rules.BondDampingRatio * MathF.Sqrt(stiffness * reducedWeight);
            float forceX = stiffness * (targetX - child.PositionX) - damping * (child.VelocityX - parent.VelocityX);
            float forceY = stiffness * (targetY - child.PositionY) - damping * (child.VelocityY - parent.VelocityY);
            child.ForceX += forceX;
            child.ForceY += forceY;
            parent.ForceX -= forceX;
            parent.ForceY -= forceY;

            float leverX = child.PositionX - parent.PositionX;
            float leverY = child.PositionY - parent.PositionY;
            parent.Torque -= leverX * forceY - leverY * forceX;

            float angleStiffness = isRigid ? rules.RigidAngleStiffness : rules.AngleStiffness;
            float angleError = EvolutionGenomeComparer.WrapAngle(parent.Angle + child.RestAngle - child.Angle);
            float angleDamping = 2 * rules.BondDampingRatio * MathF.Sqrt(angleStiffness * child.MomentOfInertia);
            float turning = angleStiffness * angleError - angleDamping * (child.AngularVelocity - parent.AngularVelocity);
            child.Torque += turning;
            parent.Torque -= turning;
        }
    }

    /// <summary>Dots are soft discs: overlapping ones push each other apart, and the push is damped so they do not bounce forever.</summary>
    void AddCollisionForces()
    {
        for (int dotIndex = 0; dotIndex < gridBuiltDotCount; dotIndex++)
        {
            EvolutionDot first = dots[dotIndex];
            if (first.IsDestroyed)
                continue;

            int firstColumn = GridColumn(first.PositionX - 3), lastColumn = GridColumn(first.PositionX + 3);
            int firstRow = GridRow(first.PositionY - 3), lastRow = GridRow(first.PositionY + 3);
            for (int row = firstRow; row <= lastRow; row++)
            {
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    int cell = row * gridColumns + column;
                    for (int item = gridCellStart[cell]; item < gridCellStart[cell + 1]; item++)
                    {
                        int otherIndex = gridCellItems[item];
                        if (otherIndex <= dotIndex)
                            continue; // each pair once
                        EvolutionDot second = dots[otherIndex];
                        if (second.IsDestroyed)
                            continue;
                        PushApartIfOverlapping(first, second);
                    }
                }
            }
        }
    }

    void PushApartIfOverlapping(EvolutionDot first, EvolutionDot second)
    {
        float offsetX = second.PositionX - first.PositionX;
        float offsetY = second.PositionY - first.PositionY;
        float touchDistance = first.Radius + second.Radius;
        float distanceSquared = offsetX * offsetX + offsetY * offsetY;
        if (distanceSquared >= touchDistance * touchDistance)
            return;

        float distance = MathF.Sqrt(distanceSquared);
        if (distance < 0.0001f)
        {
            offsetX = 0.0001f;
            offsetY = 0;
            distance = 0.0001f;
        }
        float normalX = offsetX / distance;
        float normalY = offsetY / distance;
        float overlap = touchDistance - distance;

        float closingSpeed = (first.VelocityX - second.VelocityX) * normalX + (first.VelocityY - second.VelocityY) * normalY;
        float reducedWeight = first.Weight * second.Weight / (first.Weight + second.Weight);
        float damping = closingSpeed > 0 ? 2 * 0.25f * MathF.Sqrt(rules.CollisionStiffness * reducedWeight) * closingSpeed : 0;
        float push = rules.CollisionStiffness * overlap + damping;

        first.ForceX -= normalX * push;
        first.ForceY -= normalY * push;
        second.ForceX += normalX * push;
        second.ForceY += normalY * push;
    }

    /// <summary>Motion dots push along their facing, motor dots twist. The amounts were set by the brain (or by chance) and paid for with energy.</summary>
    void AddActuatorForces()
    {
        foreach (EvolutionDot dot in dots)
        {
            if (dot.IsDestroyed || dot.Organism is not { IsAlive: true })
                continue;
            if (dot.DotType == EvolutionDotType.Motion)
            {
                float cosine = MathF.Cos(dot.Angle);
                float sine = MathF.Sin(dot.Angle);
                dot.ForceX += (dot.AppliedThrustX * cosine - dot.AppliedThrustY * sine) * rules.MaximumThrust;
                dot.ForceY += (dot.AppliedThrustX * sine + dot.AppliedThrustY * cosine) * rules.MaximumThrust;
            }
            else if (dot.DotType == EvolutionDotType.Motor)
            {
                dot.Torque += dot.AppliedTorque * rules.MaximumTorque;
            }
        }
    }

    /// <summary>Air drag slows every dot (a heavier one more slowly); the angular momentum of a disc is its moment of inertia times its spin.</summary>
    void Integrate(float stepSeconds)
    {
        foreach (EvolutionDot dot in dots)
        {
            if (dot.IsDestroyed)
                continue;

            dot.VelocityX += dot.ForceX / dot.Weight * stepSeconds;
            dot.VelocityY += dot.ForceY / dot.Weight * stepSeconds;
            float slowdown = MathF.Exp(-rules.AirDragPerSecond * stepSeconds / dot.Weight);
            dot.VelocityX *= slowdown;
            dot.VelocityY *= slowdown;
            float speedSquared = dot.VelocityX * dot.VelocityX + dot.VelocityY * dot.VelocityY;
            if (speedSquared > rules.MaximumSpeed * rules.MaximumSpeed)
            {
                float scale = rules.MaximumSpeed / MathF.Sqrt(speedSquared);
                dot.VelocityX *= scale;
                dot.VelocityY *= scale;
            }
            dot.PositionX += dot.VelocityX * stepSeconds;
            dot.PositionY += dot.VelocityY * stepSeconds;
            BounceOffWalls(dot);

            dot.AngularVelocity += dot.Torque / dot.MomentOfInertia * stepSeconds;
            dot.AngularVelocity *= MathF.Exp(-rules.AngularDragPerSecond * stepSeconds / dot.MomentOfInertia);
            dot.AngularVelocity = Math.Clamp(dot.AngularVelocity, -12f, 12f);
            dot.Angle = EvolutionGenomeComparer.WrapAngle(dot.Angle + dot.AngularVelocity * stepSeconds);
        }
    }

    void BounceOffWalls(EvolutionDot dot)
    {
        if (dot.PositionX < dot.Radius) { dot.PositionX = dot.Radius; dot.VelocityX = MathF.Abs(dot.VelocityX) * rules.WallBounce; }
        else if (dot.PositionX > rules.WorldWidth - dot.Radius) { dot.PositionX = rules.WorldWidth - dot.Radius; dot.VelocityX = -MathF.Abs(dot.VelocityX) * rules.WallBounce; }
        if (dot.PositionY < dot.Radius) { dot.PositionY = dot.Radius; dot.VelocityY = MathF.Abs(dot.VelocityY) * rules.WallBounce; }
        else if (dot.PositionY > rules.WorldHeight - dot.Radius) { dot.PositionY = rules.WorldHeight - dot.Radius; dot.VelocityY = -MathF.Abs(dot.VelocityY) * rules.WallBounce; }
    }
}
