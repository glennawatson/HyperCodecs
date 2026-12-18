// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Partitions a caller-owned workspace into compact chroma planes and one reusable segment.</summary>
/// <param name="Size">The luma raster dimensions.</param>
/// <param name="Chroma">The compact chroma dimensions.</param>
/// <param name="Format">The chroma placement and color transform.</param>
/// <param name="ChromaBytes">The byte count of both compact planes combined.</param>
/// <param name="Length">The complete workspace length.</param>
internal readonly record struct TiffLumaChromaWorkspace(ImageSize Size, ImageSize Chroma, TiffLumaChromaFormat Format, int ChromaBytes, int Length)
{
    /// <summary>Measures the workspace, eliding compact planes at full chroma resolution.</summary>
    /// <param name="size">The output dimensions.</param>
    /// <param name="format">The page's chroma layout.</param>
    /// <param name="segmentBytes">The size of the reusable segment, or zero for direct reads.</param>
    /// <returns>Checked workspace boundaries.</returns>
    /// <exception cref="InvalidDataException">The required workspace cannot fit in a managed buffer.</exception>
    internal static TiffLumaChromaWorkspace Measure(ImageSize size, in TiffLumaChromaFormat format, int segmentBytes)
    {
        var chroma = TiffLumaChromaFormat.ChromaSize(size, format.Sampling);
        var chromaBytes = format.Sampling == new ImageSize(1, 1) ? 0 : chroma.Width * chroma.Height * TiffLumaChromaSegmentSize.ChromaComponents;
        var length = chromaBytes + (long)segmentBytes;
        return length <= Array.MaxLength
            ? new(size, chroma, format, chromaBytes, (int)length)
            : throw new InvalidDataException("The TIFF YCbCr workspace is too large.");
    }

    /// <summary>Maps the staging planes and the caller's red-green-blue-alpha destination.</summary>
    /// <param name="output">The packed destination pixels.</param>
    /// <param name="work">The rented workspace.</param>
    /// <returns>The views needed by the shared reconstruction code.</returns>
    internal TiffLumaChromaRaster Raster(Span<byte> output, Span<byte> work)
    {
        var plane = ChromaBytes / TiffLumaChromaSegmentSize.ChromaComponents;
        return new(output, work[..plane], work.Slice(plane, plane), Size, Chroma, Format);
    }
}
