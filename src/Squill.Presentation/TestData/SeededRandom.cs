namespace Squill.Presentation.TestData;

/// <summary>A tiny deterministic SplitMix64 generator: the same seed always gives the same sequence on every runtime. Not for security, only for reproducible test data.</summary>
internal sealed class SeededRandom(int seed)
{
    private ulong _state = (ulong)seed;

    /// <summary>Gets the next 64 random bits.</summary>
    private ulong NextBits()
    {
        var z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Gets a double in [0, 1).</summary>
    public double NextDouble() => (NextBits() >> 11) * (1.0 / (1UL << 53));

    /// <summary>Gets a long in [0, <paramref name="max"/>) (a slight modulo bias is accepted).</summary>
    public long NextInt64(long max) => max <= 0 ? 0 : (long)(NextBits() % (ulong)max);

    /// <summary>Gets a long in [<paramref name="min"/>, <paramref name="max"/>).</summary>
    public long NextInt64(long min, long max) => min + NextInt64(max - min);

    /// <summary>Gets an int in [0, <paramref name="max"/>).</summary>
    public int Next(int max) => (int)NextInt64(max);

    /// <summary>Gets an int in [<paramref name="min"/>, <paramref name="max"/>).</summary>
    public int Next(int min, int max) => (int)NextInt64(min, max);

    /// <summary>Fills <paramref name="buffer"/> with random bytes.</summary>
    public void NextBytes(Span<byte> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
            buffer[i] = (byte)NextBits();
    }
}
