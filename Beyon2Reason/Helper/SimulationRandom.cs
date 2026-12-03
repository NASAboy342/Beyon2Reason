namespace Beyon2Reason.Helper;

/// <summary>Stateless, deterministic hashing: the same input always gives the same value, whichever thread asks.</summary>
public static class SimulationRandom
{
    public static uint HashValues(uint seed, uint firstValue, uint secondValue)
    {
        unchecked
        {
            uint hash = (seed * 0x9E3779B1u) ^ (firstValue * 0x85EBCA6Bu) ^ (secondValue * 0xC2B2AE35u);
            hash ^= hash >> 16;
            hash *= 0x7FEB352Du;
            hash ^= hash >> 15;
            hash *= 0x846CA68Bu;
            hash ^= hash >> 16;
            return hash;
        }
    }

    /// <summary>Turns a hash into a number from 0 (included) up to 1 (not included).</summary>
    public static float ToFraction(uint hash) => (hash >> 8) * (1f / 16777216f);
}
