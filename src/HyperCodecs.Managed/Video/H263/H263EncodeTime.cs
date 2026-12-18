// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The picture clock and the counter value to write.</summary>
/// <param name="Reference">The current temporal reference.</param>
/// <param name="Clock">The sequence's picture clock.</param>
internal readonly record struct H263EncodeTime(int Reference, H263PictureClock Clock)
{
    /// <summary>The width of the low temporal reference field.</summary>
    internal const int LowBits = 8;

    /// <summary>The width of the high temporal reference field when a custom clock is used.</summary>
    internal const int HighBits = 2;

    /// <summary>The mask of a complete ten-bit temporal reference.</summary>
    private const int ExtendedTimeMask = 0x3FF;

    /// <summary>Gets the next reference modulo the current picture clock width.</summary>
    internal int NextReference => (Reference + 1) & (Clock.IsCustom ? ExtendedTimeMask : byte.MaxValue);
}
