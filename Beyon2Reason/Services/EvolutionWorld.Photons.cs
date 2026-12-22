using Beyon2Reason.Enums;

namespace Beyon2Reason.Services;

public partial class EvolutionWorld
{
    const float PhotonCellSize = 6;

    float[] photonPositionX = Array.Empty<float>();
    float[] photonPositionY = Array.Empty<float>();
    float[] photonVelocityX = Array.Empty<float>();
    float[] photonVelocityY = Array.Empty<float>();
    bool[] photonIsAbsorbed = Array.Empty<bool>();
    int[] photonCellHead = Array.Empty<int>();
    int[] photonNextInCell = Array.Empty<int>();
    int photonCount;
    int photonGridColumns;
    int photonGridRows;

    public ReadOnlySpan<float> PhotonPositionsX => photonPositionX.AsSpan(0, photonCount);
    public ReadOnlySpan<float> PhotonPositionsY => photonPositionY.AsSpan(0, photonCount);
    public IReadOnlyList<EvolutionEntropySource> EntropySources => entropySources;

    void InitializePhotons()
    {
        int capacity = rules.MaximumPhotonCount;
        photonPositionX = new float[capacity];
        photonPositionY = new float[capacity];
        photonVelocityX = new float[capacity];
        photonVelocityY = new float[capacity];
        photonIsAbsorbed = new bool[capacity];
        photonNextInCell = new int[capacity];
        photonGridColumns = (int)MathF.Ceiling(rules.WorldWidth / PhotonCellSize);
        photonGridRows = (int)MathF.Ceiling(rules.WorldHeight / PhotonCellSize);
        photonCellHead = new int[photonGridColumns * photonGridRows];
    }

    /// <summary>Sources give off photons in random directions until the photon limit is reached; photons fly straight and leave at the world's edge.</summary>
    void EmitAndMovePhotons(float deltaSeconds)
    {
        foreach (EvolutionEntropySource source in entropySources)
        {
            source.EmissionRemainder += rules.PhotonsPerSourcePerSecond * deltaSeconds;
            while (source.EmissionRemainder >= 1)
            {
                source.EmissionRemainder -= 1;
                if (photonCount >= rules.MaximumPhotonCount)
                {
                    source.EmissionRemainder = 0; // at the limit a source does not save up photons for later
                    break;
                }
                double direction = random.NextDouble() * 2 * Math.PI;
                photonPositionX[photonCount] = source.PositionX;
                photonPositionY[photonCount] = source.PositionY;
                photonVelocityX[photonCount] = (float)Math.Cos(direction) * rules.PhotonSpeed;
                photonVelocityY[photonCount] = (float)Math.Sin(direction) * rules.PhotonSpeed;
                photonIsAbsorbed[photonCount] = false;
                photonCount++;
            }
        }

        for (int photonIndex = 0; photonIndex < photonCount; photonIndex++)
        {
            photonPositionX[photonIndex] += photonVelocityX[photonIndex] * deltaSeconds;
            photonPositionY[photonIndex] += photonVelocityY[photonIndex] * deltaSeconds;
            bool isOutside = photonPositionX[photonIndex] < 0 || photonPositionX[photonIndex] >= rules.WorldWidth
                || photonPositionY[photonIndex] < 0 || photonPositionY[photonIndex] >= rules.WorldHeight;
            if (isOutside)
                photonIsAbsorbed[photonIndex] = true;
        }
        RemoveAbsorbedPhotons();
    }

    /// <summary>A dot that decays away turns back into light: a random number of photons (between the two rules) leave it in random directions, up to the photon limit.</summary>
    void ReleasePhotonsFromDecay(EvolutionDot dot)
    {
        int count = random.Next(rules.DecayPhotonsMinimum, rules.DecayPhotonsMaximum + 1);
        for (int emitted = 0; emitted < count && photonCount < rules.MaximumPhotonCount; emitted++)
        {
            double direction = random.NextDouble() * 2 * Math.PI;
            photonPositionX[photonCount] = dot.PositionX;
            photonPositionY[photonCount] = dot.PositionY;
            photonVelocityX[photonCount] = (float)Math.Cos(direction) * rules.PhotonSpeed;
            photonVelocityY[photonCount] = (float)Math.Sin(direction) * rules.PhotonSpeed;
            photonIsAbsorbed[photonCount] = false;
            photonCount++;
        }
    }

    /// <summary>Photons go through everything except leaves: a leaf takes every photon that touches it and turns it into energy.</summary>
    void AbsorbPhotonsIntoLeaves()
    {
        if (photonCount == 0)
            return;

        Array.Fill(photonCellHead, -1);
        for (int photonIndex = 0; photonIndex < photonCount; photonIndex++)
        {
            int cell = PhotonCellRow(photonPositionY[photonIndex]) * photonGridColumns + PhotonCellColumn(photonPositionX[photonIndex]);
            photonNextInCell[photonIndex] = photonCellHead[cell];
            photonCellHead[cell] = photonIndex;
        }

        PushDotsWithPhotons();

        foreach (EvolutionDot leaf in dots)
        {
            if (leaf.IsDestroyed || leaf.DotType != EvolutionDotType.Leaf || leaf.Organism is not { IsAlive: true } organism)
                continue;

            float reach = leaf.Radius + 0.5f;
            int firstColumn = PhotonCellColumn(leaf.PositionX - reach), lastColumn = PhotonCellColumn(leaf.PositionX + reach);
            int firstRow = PhotonCellRow(leaf.PositionY - reach), lastRow = PhotonCellRow(leaf.PositionY + reach);
            for (int row = firstRow; row <= lastRow; row++)
            {
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    for (int photonIndex = photonCellHead[row * photonGridColumns + column]; photonIndex >= 0; photonIndex = photonNextInCell[photonIndex])
                    {
                        if (photonIsAbsorbed[photonIndex])
                            continue;
                        if (Square(photonPositionX[photonIndex] - leaf.PositionX) + Square(photonPositionY[photonIndex] - leaf.PositionY) > reach * reach)
                            continue;
                        photonIsAbsorbed[photonIndex] = true;
                        leaf.SecondsSinceLit = 0;
                        AddEnergy(organism, rules.PhotonEnergy);
                    }
                }
            }
        }
        RemoveAbsorbedPhotons();
    }

    /// <summary>
    /// Light pressure on leaves only: a photon that touches a leaf (and is absorbed by it) nudges the leaf the way the photon was flying,
    /// which is away from the entropy source. Every other dot type feels nothing. Over time it keeps plants from crowding the source.
    /// </summary>
    void PushDotsWithPhotons()
    {
        if (rules.PhotonPush <= 0)
            return;
        RunInRanges(dots.Count, (start, end) =>
        {
        for (int dotIndex = start; dotIndex < end; dotIndex++)
        {
            EvolutionDot dot = dots[dotIndex];
            if (dot.IsDestroyed || dot.DotType != EvolutionDotType.Leaf)
                continue;
            float reach = dot.Radius + 0.5f;
            int firstColumn = PhotonCellColumn(dot.PositionX - reach), lastColumn = PhotonCellColumn(dot.PositionX + reach);
            int firstRow = PhotonCellRow(dot.PositionY - reach), lastRow = PhotonCellRow(dot.PositionY + reach);
            for (int row = firstRow; row <= lastRow; row++)
            {
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    for (int photonIndex = photonCellHead[row * photonGridColumns + column]; photonIndex >= 0; photonIndex = photonNextInCell[photonIndex])
                    {
                        if (Square(photonPositionX[photonIndex] - dot.PositionX) + Square(photonPositionY[photonIndex] - dot.PositionY) > reach * reach)
                            continue;
                        float impulse = rules.PhotonPush / (dot.Weight * rules.PhotonSpeed);
                        dot.VelocityX += photonVelocityX[photonIndex] * impulse;
                        dot.VelocityY += photonVelocityY[photonIndex] * impulse;
                    }
                }
            }
        }
        });
    }

    void RemoveAbsorbedPhotons()
    {
        int photonIndex = 0;
        while (photonIndex < photonCount)
        {
            if (!photonIsAbsorbed[photonIndex])
            {
                photonIndex++;
                continue;
            }
            int lastIndex = --photonCount;
            photonPositionX[photonIndex] = photonPositionX[lastIndex];
            photonPositionY[photonIndex] = photonPositionY[lastIndex];
            photonVelocityX[photonIndex] = photonVelocityX[lastIndex];
            photonVelocityY[photonIndex] = photonVelocityY[lastIndex];
            photonIsAbsorbed[photonIndex] = photonIsAbsorbed[lastIndex];
            photonIsAbsorbed[lastIndex] = false;
        }
    }

    int PhotonCellColumn(float positionX) => Math.Clamp((int)(positionX / PhotonCellSize), 0, photonGridColumns - 1);

    int PhotonCellRow(float positionY) => Math.Clamp((int)(positionY / PhotonCellSize), 0, photonGridRows - 1);
}
