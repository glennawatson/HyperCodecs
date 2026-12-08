// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A seeded xorshift sequence, so synthetic test content is the same on every run.</summary>
/// <param name="seed">A nonzero seed.</param>
internal sealed class Vp6TestRandom(uint seed)
{
    /// <summary>The first xorshift shift.</summary>
    private const int FirstShift = 13;

    /// <summary>The second xorshift shift.</summary>
    private const int SecondShift = 17;

    /// <summary>The third xorshift shift.</summary>
    private const int ThirdShift = 5;

    /// <summary>The current state.</summary>
    private uint _state = seed;

    /// <summary>Gives a value from zero up to, but not including, a limit.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>The value.</returns>
    internal int Next(int limit) => (int)(NextValue() % (uint)limit);

    /// <summary>Gives a value from a start up to, but not including, a limit.</summary>
    /// <param name="start">The smallest value.</param>
    /// <param name="limit">The limit, above the start.</param>
    /// <returns>The value.</returns>
    internal int Next(int start, int limit) => start + Next(limit - start);

    /// <summary>Gives a random sign.</summary>
    /// <returns>Whether the value is negative.</returns>
    internal bool NextIsNegative() => (NextValue() & 1) != 0;

    /// <summary>Advances the sequence.</summary>
    /// <returns>The next value.</returns>
    private uint NextValue()
    {
        _state ^= _state << FirstShift;
        _state ^= _state >> SecondShift;
        _state ^= _state << ThirdShift;
        return _state;
    }
}
