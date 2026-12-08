// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Describes forward-written 8-bit grayscale and luma-chroma TIFF segments.</summary>
/// <param name="Geometry">The visible raster and stored strip or tile dimensions.</param>
/// <param name="Sampling">The luma dimensions of each chroma unit.</param>
/// <param name="UnitRowBytes">The number of bytes for one row of interleaved units.</param>
/// <param name="Compression">The compression tag to write.</param>
/// <param name="Photometric">The sample interpretation stored in the directory.</param>
internal readonly record struct Tiff8BitSegmentLayout(
    TiffGeometry Geometry,
    ImageSize Sampling,
    int UnitRowBytes,
    uint Compression,
    TiffPhotometric Photometric)
{
    /// <summary>The recommended strip size in TIFF 6.0 Section 7.</summary>
    private const int TargetStripBytes = 8_192;

    /// <summary>Gets the visible page dimensions.</summary>
    internal ImageSize Size => Geometry.Size;

    /// <summary>Gets the number of rows in a full strip.</summary>
    internal int RowsPerStrip => Geometry.Height;

    /// <summary>Gets the number of independently stored segments.</summary>
    internal int Count => Geometry.Across * Geometry.Down;

    /// <summary>Gets the number of channels in the TIFF strip.</summary>
    internal int Components => Photometric == TiffPhotometric.LumaChroma ? TiffRedGreenBlue8.Components : 1;

    /// <summary>Gets the complete strip's decoded byte count.</summary>
    internal int FullStripBytes => UnitRowBytes * (RowsPerStrip / Sampling.Height);

    /// <summary>Gets the total input bytes in one complete strip of red-green-blue-alpha.</summary>
    internal int FullInputBytes => RowsPerStrip * Size.Width * ImageSize.PixelBytes;

    /// <summary>Builds a strip layout whose dimensions obey the Section 21 sampling-unit constraints.</summary>
    /// <param name="size">The source raster dimensions.</param>
    /// <param name="subsampling">The requested sample spacing.</param>
    /// <param name="compression">Uncompressed, LZW, or Deflate.</param>
    /// <returns>The validated strip layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The sampling, image dimensions, or compression cannot be written.</exception>
    internal static Tiff8BitSegmentLayout Create(ImageSize size, TiffChromaSubsampling subsampling, TiffEncodingCompression compression)
    {
        const int Half = 2;
        const int Quarter = 4;
        var sampling = subsampling switch
        {
            TiffChromaSubsampling.Full => new ImageSize(1, 1),
            TiffChromaSubsampling.HalfHorizontal => new ImageSize(Half, 1),
            TiffChromaSubsampling.HalfBoth => new ImageSize(Half, Half),
            TiffChromaSubsampling.QuarterHorizontal => new ImageSize(Quarter, 1),
            TiffChromaSubsampling.QuarterHorizontalHalfVertical => new ImageSize(Quarter, Half),
            TiffChromaSubsampling.QuarterBoth => new ImageSize(Quarter, Quarter),
            _ => throw new ArgumentOutOfRangeException(nameof(subsampling)),
        };
        ArgumentOutOfRangeException.ThrowIfNotEqual(size.Width % sampling.Width, 0, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(size.Height % sampling.Height, 0, nameof(size));
        compression = NormalizeCompression(compression);
        var bytesPerUnitRow = (size.Width / sampling.Width) * ((sampling.Width * sampling.Height) + TiffLumaChromaSegmentSize.ChromaComponents);
        var target = compression is TiffEncodingCompression.Deflate or TiffEncodingCompression.Zstandard
            ? TiffDeflateRaster.TargetStripBytes
            : TargetStripBytes;
        var unitRows = Math.Clamp(target / bytesPerUnitRow, 1, size.Height / sampling.Height);
        return new(new(size, size.Width, unitRows * sampling.Height, false), sampling, bytesPerUnitRow, (uint)compression, TiffPhotometric.LumaChroma);
    }

    /// <summary>Gets the number of sample bytes stored in an uncompressed strip.</summary>
    /// <param name="index">The strip's zero-based index.</param>
    /// <returns>The strip's byte count, without alignment padding.</returns>
    internal int StripBytes(int index) => UnitRowBytes * (Math.Min(RowsPerStrip, Size.Height - (index * RowsPerStrip)) / Sampling.Height);

    /// <summary>Selects an allowed non-JPEG compression without horizontal prediction.</summary>
    /// <param name="compression">The caller's requested compression.</param>
    /// <returns>The normalized tag value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The compression is not supported by the luma-chroma writer.</exception>
    private static TiffEncodingCompression NormalizeCompression(TiffEncodingCompression compression)
    {
        if (compression == TiffEncodingCompression.Default)
        {
            return TiffEncodingCompression.Uncompressed;
        }

        return compression is TiffEncodingCompression.Uncompressed or TiffEncodingCompression.Lzw or TiffEncodingCompression.Deflate or TiffEncodingCompression.Zstandard
            ? compression
            : throw new ArgumentOutOfRangeException(nameof(compression));
    }
}
