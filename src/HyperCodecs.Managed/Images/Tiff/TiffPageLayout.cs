// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>A page's validated sample layout and indexed segment ranges.</summary>
/// <param name="geometry">The placement of the encoded segments.</param>
/// <param name="samples">The format of each decompressed pixel.</param>
/// <param name="coding">The codec settings common to the segments.</param>
/// <param name="offsets">The file offset of each segment.</param>
/// <param name="lengths">The encoded length of each segment.</param>
/// <param name="palette">The palette values, when indexed.</param>
/// <param name="jpeg">The container's JPEG settings for Compression 7.</param>
internal readonly ref struct TiffPageLayout(
    TiffGeometry geometry,
    TiffSampleLayout samples,
    TiffSegmentFormat coding,
    TiffIntegerField offsets,
    TiffIntegerField lengths,
    TiffIntegerField palette,
    TiffJpegLayout jpeg)
{
    /// <summary>The file offsets in plane, row, and column order.</summary>
    private readonly TiffIntegerField _offsets = offsets;

    /// <summary>The encoded lengths in plane, row, and column order.</summary>
    private readonly TiffIntegerField _lengths = lengths;

    /// <summary>Gets the arrangement of strips or tiles.</summary>
    internal TiffGeometry Geometry { get; } = geometry;

    /// <summary>Gets the sample layout in the uncompressed segments.</summary>
    internal TiffSampleLayout Samples { get; } = samples;

    /// <summary>Gets the compression settings before the segment height is known.</summary>
    internal TiffSegmentFormat Coding { get; } = coding;

    /// <summary>Gets the color map or an empty field.</summary>
    internal TiffIntegerField Palette { get; } = palette;

    /// <summary>Gets the shared JPEG settings for a Compression 7 page.</summary>
    internal TiffJpegLayout Jpeg { get; } = jpeg;

    /// <summary>Gets the placement and conversion for non-JPEG luma-chroma samples.</summary>
    internal TiffLumaChromaFormat Chroma { get; private init; }

    /// <summary>Gets the number of spatial segments per plane.</summary>
    internal int Segments => Geometry.Across * Geometry.Down;

    /// <summary>Reads only the width and height from the selected directory.</summary>
    /// <param name="source">The TIFF file.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="cancellationToken">Cancels directory and field discovery.</param>
    /// <returns>The visible dimensions in stored row and column order.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        var directory = TiffDirectoryReader.ReadPage(source, pageIndex, cancellationToken);
        return new TiffPageFields(source, directory, cancellationToken).GetSize();
    }

    /// <summary>Reads the selected page's layout without touching the encoded pixels.</summary>
    /// <param name="source">The TIFF file.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="cancellationToken">Cancels directory and field discovery.</param>
    /// <returns>The sample layout and the checked segment array views.</returns>
    /// <exception cref="InvalidDataException">The segment arrays do not match the declared geometry.</exception>
    internal static TiffPageLayout Read(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        var directory = TiffDirectoryReader.ReadPage(source, pageIndex, cancellationToken);
        var fields = new TiffPageFields(source, directory, cancellationToken);
        var size = fields.GetSize();
        var geometry = TiffGeometry.Read(fields, size);
        var samples = TiffSampleLayout.Read(fields);
        var offsets = fields.Integers(geometry.Tiled ? TiffTag.TileOffsets : TiffTag.StripOffsets);
        var lengths = fields.Integers(geometry.Tiled ? TiffTag.TileByteCounts : TiffTag.StripByteCounts);
        var spatialCount = (long)geometry.Across * geometry.Down;
        if (spatialCount > int.MaxValue / samples.Planes || spatialCount * samples.Planes != offsets.Count || offsets.Count != lengths.Count)
        {
            throw new InvalidDataException("The TIFF segment arrays do not match the page geometry.");
        }

        var palette = fields.Integers(TiffTag.ColorMap);
        ValidatePalette(samples, palette);
        var coding = ReadCoding(fields, geometry.Width, samples);
        var jpeg = coding.Compression == TiffCompression.Jpeg ? TiffJpegLayout.Read(fields, samples, coding) : default;
        var chroma = samples.Photo == TiffPhotometric.LumaChroma && coding.Compression != TiffCompression.Jpeg
            ? TiffLumaChromaFormat.Read(fields, samples, geometry)
            : default;
        return new(geometry, samples, coding, offsets, lengths, palette, jpeg) { Chroma = chroma };
    }

    /// <summary>Returns the checked encoded range of a strip or tile.</summary>
    /// <param name="source">The same TIFF file used to read the layout.</param>
    /// <param name="segment">The row-major spatial segment index.</param>
    /// <param name="plane">The channel plane index (zero for chunky data).</param>
    /// <returns>The encoded segment bytes.</returns>
    /// <exception cref="InvalidDataException">The segment data lies outside the file.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> EncodedSegment(ReadOnlySpan<byte> source, int segment, int plane) =>
        source[GetEncodedSegmentRange(source.Length, segment, plane)];

    /// <summary>Finds the validated byte range of a strip or tile.</summary>
    /// <param name="sourceLength">The length of the same TIFF used to read the layout.</param>
    /// <param name="segment">The row-major spatial segment index.</param>
    /// <param name="plane">The channel plane index (zero for chunky data).</param>
    /// <returns>The bounds of the encoded segment.</returns>
    /// <exception cref="InvalidDataException">The segment data lies outside the file.</exception>
    internal Range GetEncodedSegmentRange(int sourceLength, int segment, int plane)
    {
        var index = (plane * Segments) + segment;
        var offset = _offsets.Get(index);
        var length = _lengths.Get(index);
        if (length == 0 || length > (ulong)sourceLength || offset > (ulong)sourceLength - length)
        {
            throw new InvalidDataException("A TIFF strip or tile lies outside the supplied file.");
        }

        return new((int)offset, (int)(offset + length));
    }

    /// <summary>Checks the palette size specified by the sample depth.</summary>
    /// <param name="samples">The page's sample layout.</param>
    /// <param name="palette">The ColorMap field.</param>
    /// <exception cref="InvalidDataException">The color map size does not match the index depth.</exception>
    private static void ValidatePalette(TiffSampleLayout samples, TiffIntegerField palette)
    {
        if (samples.Photo == TiffPhotometric.Palette && palette.Count != TiffRedGreenBlue8.Components * (1 << samples.Bits))
        {
            throw new InvalidDataException("The TIFF color map does not contain one RGB color per index.");
        }
    }

    /// <summary>Reads the shared segment coding fields.</summary>
    /// <param name="fields">The page fields.</param>
    /// <param name="width">The encoded width of a strip or tile.</param>
    /// <param name="samples">The page's sample layout.</param>
    /// <returns>The codec settings, with the height left for each segment.</returns>
    /// <exception cref="InvalidDataException">The compression or fill order is inconsistent with the sample layout.</exception>
    /// <exception cref="NotSupportedException">The compression identifier is not supported.</exception>
    private static TiffSegmentFormat ReadCoding(TiffPageFields fields, int width, TiffSampleLayout samples)
    {
        var compression = fields.Scalar(TiffTag.Compression, TiffCompression.Uncompressed);
        if (TiffCompression.IsFax(compression) && (samples.Bits != 1 || samples.Samples != 1))
        {
            throw new InvalidDataException("CCITT TIFF compression requires one bit per pixel.");
        }

        return TiffCompression.CreateFormat(compression, width, fields.Scalar(TiffTag.FillOrder, 1), fields.Scalar(TiffTag.T4Options, 0), fields.Scalar(TiffTag.T6Options, 0));
    }
}
