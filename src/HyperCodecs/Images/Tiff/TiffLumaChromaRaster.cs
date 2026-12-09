// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Holds temporary samples for chroma reconstruction across segment boundaries.</summary>
/// <param name="pixels">The caller's packed red-green-blue-alpha page, used to stage full-resolution components.</param>
/// <param name="chromaBlue">The compact blue chroma plane, or empty at full resolution.</param>
/// <param name="chromaRed">The compact red chroma plane, or empty at full resolution.</param>
/// <param name="size">The luma and output dimensions.</param>
/// <param name="chromaSize">The dimensions of each chroma plane.</param>
/// <param name="format">The chroma placement and coding ranges.</param>
internal readonly ref struct TiffLumaChromaRaster(Span<byte> pixels, Span<byte> chromaBlue, Span<byte> chromaRed, ImageSize size, ImageSize chromaSize, TiffLumaChromaFormat format)
{
    /// <summary>Gets the packed page pixels.</summary>
    internal Span<byte> Pixels { get; } = pixels;

    /// <summary>Gets the subsampled blue chroma samples.</summary>
    internal Span<byte> ChromaBlue { get; } = chromaBlue;

    /// <summary>Gets the subsampled red chroma samples.</summary>
    internal Span<byte> ChromaRed { get; } = chromaRed;

    /// <summary>Gets the output dimensions.</summary>
    internal ImageSize Size { get; } = size;

    /// <summary>Gets the dimensions of the compact chroma planes.</summary>
    internal ImageSize ChromaSize { get; } = chromaSize;

    /// <summary>Gets the sample layout and conversion.</summary>
    internal TiffLumaChromaFormat Format { get; } = format;

    /// <summary>Gets whether both chroma grids fit directly in the output staging layout.</summary>
    internal bool FullChroma => ChromaBlue.IsEmpty;
}
