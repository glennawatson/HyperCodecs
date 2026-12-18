// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests.Playback;

/// <summary>A repeatable run of numbers for building the same test input every time.</summary>
/// <param name="state">The seed, which must not be zero.</param>
internal sealed class NumberSequence(uint state)
{
    /// <summary>The state of the generator.</summary>
    private uint _state = state;

    /// <summary>Gets the next number.</summary>
    /// <param name="limit">The number to stay below.</param>
    /// <returns>A number from zero up to but not including the limit.</returns>
    internal int Next(int limit)
    {
        _state = XorShift32.Next(_state);
        return (int)(_state % (uint)limit);
    }
}
