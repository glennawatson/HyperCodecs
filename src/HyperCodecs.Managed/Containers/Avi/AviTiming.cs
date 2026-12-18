// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Avi;

/// <summary>The clock of one AVI stream, from its stream header.</summary>
/// <param name="Scale">The time scale: <paramref name="Rate"/> divided by this is the stream's units a second.</param>
/// <param name="Rate">The units a second, multiplied by <paramref name="Scale"/>.</param>
/// <param name="Start">The units before the stream's first chunk.</param>
/// <param name="SampleSize">The bytes in one unit when the stream's chunks hold any number of units, or 0 when each chunk is one unit.</param>
internal readonly record struct AviTiming(uint Scale, uint Rate, uint Start, int SampleSize)
{
    /// <summary>Gets the time in seconds of a number of units.</summary>
    /// <param name="units">The units.</param>
    /// <returns>The seconds.</returns>
    internal double Seconds(double units) => units * Scale / Rate;

    /// <summary>Gets the units a chunk holds.</summary>
    /// <param name="length">The chunk's bytes.</param>
    /// <returns>The units.</returns>
    internal double UnitsOf(long length) => SampleSize > 0 ? (double)length / SampleSize : 1;
}
