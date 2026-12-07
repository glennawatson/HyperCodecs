// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.OpenExr;

/// <summary>The offset and storage type of one channel plane within a scanline.</summary>
/// <param name="OffsetFactor">The plane offset divided by the scanline width.</param>
/// <param name="Type">The stored sample representation.</param>
/// <param name="SampleSize">The sample size in bytes, or zero for an absent plane.</param>
internal readonly record struct OpenExrSample(int OffsetFactor, OpenExrSampleType Type, int SampleSize)
{
    /// <summary>Reads the sample without clamping or changing its numeric scale.</summary>
    /// <param name="row">The packed channel planes in a scanline.</param>
    /// <param name="width">The scanline width in pixels.</param>
    /// <param name="x">The pixel column within the scanline.</param>
    /// <param name="fallback">The value for an absent channel.</param>
    /// <returns>The sample converted to a single-precision float.</returns>
    internal float Read(ReadOnlySpan<byte> row, int width, int x, float fallback)
    {
        if (SampleSize == 0)
        {
            return fallback;
        }

        var sample = row[((OffsetFactor * width) + (x * SampleSize))..];
        return Type switch
        {
            OpenExrSampleType.Half => (float)BinaryPrimitives.ReadHalfLittleEndian(sample),
            OpenExrSampleType.Float => BinaryPrimitives.ReadSingleLittleEndian(sample),
            _ => BinaryPrimitives.ReadUInt32LittleEndian(sample),
        };
    }
}
