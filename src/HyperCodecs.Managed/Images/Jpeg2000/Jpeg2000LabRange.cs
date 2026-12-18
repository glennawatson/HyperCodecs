// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Interprets an integer Lab channel under T.801 M.11.7.4.1, equation M-18.</summary>
/// <param name="Scale">The physical Lab value represented by one code step.</param>
/// <param name="Offset">The effective bias in integer code units.</param>
/// <param name="Minimum">The smallest stored sample.</param>
/// <param name="Maximum">The largest stored sample.</param>
internal readonly record struct Jpeg2000LabRange(double Scale, double Offset, long Minimum, long Maximum)
{
    /// <summary>Creates a range from the resolved explicit or default channel parameters.</summary>
    /// <param name="channel">The mapped integer colour channel.</param>
    /// <param name="parameters">The optional enumerated fields.</param>
    /// <param name="defaultRange">The default physical range.</param>
    /// <param name="defaultOffset">The default offset as a fraction of the unsigned code count.</param>
    /// <returns>The mapping from stored samples to one physical Lab channel.</returns>
    /// <exception cref="InvalidDataException">A signed one-bit range lacks a positive nominal maximum.</exception>
    internal static Jpeg2000LabRange Create(Jpeg2000RowChannel channel, Jpeg2000CieLabChannel? parameters, double defaultRange, double defaultOffset)
    {
        // The nominal maximum excludes the sign bit (T.801 Table M.24bis).
        var maximum = channel.Maximum - channel.Bias;
        if (maximum <= 0)
        {
            throw new InvalidDataException("A JPX Lab channel must have a positive nominal maximum.");
        }

        var codeCount = channel.Maximum + 1;
        var scaledOffset = parameters?.Offset ?? (channel.Bias == 0 ? codeCount * defaultOffset : 0);
        var nominalPower = maximum == 1 ? 1 : 1L << (BitOperations.Log2((ulong)(maximum - 1)) + 1);
        var offset = scaledOffset * ((double)nominalPower / codeCount);
        return new((parameters?.Range ?? defaultRange) / maximum, offset, -channel.Bias, maximum);
    }

    /// <summary>Decodes a sample, removing any associated opacity before applying the Lab offset.</summary>
    /// <param name="value">The stored signed or unsigned sample.</param>
    /// <param name="inverseOpacity">One for straight samples, or the reciprocal of associated opacity.</param>
    /// <returns>The physical coordinate in CIELab units.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal double Decode(long value, double inverseOpacity) => (Math.Clamp(value * inverseOpacity, Minimum, Maximum) - Offset) * Scale;

    /// <summary>Decodes four samples with the same clipping and integer-to-Lab mapping.</summary>
    /// <param name="values">The stored samples.</param>
    /// <param name="inverseOpacity">The respective inverse opacity or one for straight samples.</param>
    /// <returns>The physical CIELab values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector256<double> Decode(Vector256<double> values, Vector256<double> inverseOpacity)
    {
        var clipped = Vector256.Min(Vector256.Max(values * inverseOpacity, Vector256.Create((double)Minimum)), Vector256.Create((double)Maximum));
        return (clipped - Vector256.Create(Offset)) * Scale;
    }
}
