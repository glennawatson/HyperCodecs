// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The decoded dimensions of one TIFF luma-chroma segment or component plane.</summary>
/// <param name="Width">The number of sampling units or separate samples per row.</param>
/// <param name="Rows">The stored rows of sampling units or separate samples.</param>
/// <param name="RowBytes">The unpacked byte count of one row.</param>
internal readonly record struct TiffLumaChromaSegmentSize(int Width, int Rows, int RowBytes)
{
    /// <summary>The number of chroma samples appended to each chunky unit.</summary>
    internal const int ChromaComponents = 2;

    /// <summary>Gets the required size of the segment scratch in bytes.</summary>
    internal int Length => Rows * RowBytes;

    /// <summary>Measures the stored layout described in TIFF 6.0 Section 21.</summary>
    /// <param name="width">The stored segment width in luma pixels.</param>
    /// <param name="rows">The stored segment height in luma pixels.</param>
    /// <param name="sampling">The size of a chroma sampling unit.</param>
    /// <param name="planar">Whether the color components are stored separately.</param>
    /// <param name="plane">The component index, or zero for chunky data.</param>
    /// <returns>The dimensions and checked stride needed to expand the segment.</returns>
    /// <exception cref="InvalidDataException">The expanded samples cannot fit in a managed buffer.</exception>
    internal static TiffLumaChromaSegmentSize Measure(int width, int rows, ImageSize sampling, bool planar, int plane)
    {
        var unit = planar ? 1 : (sampling.Width * sampling.Height) + ChromaComponents;
        if (!planar || plane != 0)
        {
            width = TiffLumaChromaFormat.ChromaLength(width, sampling.Width);
            rows = TiffLumaChromaFormat.ChromaLength(rows, sampling.Height);
        }

        var rowBytes = (long)width * unit;
        return rowBytes <= Array.MaxLength / rows
            ? new(width, rows, (int)rowBytes)
            : throw new InvalidDataException("The TIFF YCbCr segment cannot fit in one sample buffer.");
    }
}
