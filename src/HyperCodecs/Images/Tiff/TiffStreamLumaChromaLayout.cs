// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The coding and segment tables of a seekable TIFF luma-chroma page.</summary>
/// <param name="Grid">The offset and byte-count fields.</param>
/// <param name="Geometry">The visible and stored segment dimensions.</param>
/// <param name="Chroma">The color transform and chroma positions.</param>
/// <param name="Coding">The shared compression and byte order.</param>
/// <param name="Planar">Whether each component has its own segments.</param>
/// <param name="Predictor">Whether to undo horizontal differences.</param>
internal readonly record struct TiffStreamLumaChromaLayout(
    TiffStreamSegmentGrid Grid,
    TiffGeometry Geometry,
    TiffLumaChromaFormat Chroma,
    TiffSegmentFormat Coding,
    bool Planar,
    bool Predictor)
{
    /// <summary>The storage for three coefficients and six reference codes.</summary>
    internal const int FieldScratchBytes = (TiffRedGreenBlue8.Components + ReferenceCodes) * sizeof(ulong);

    /// <summary>The number of reference black and white values.</summary>
    private const int ReferenceCodes = 6;

    /// <summary>Gets the number of segment grids.</summary>
    internal int Planes => Planar ? TiffRedGreenBlue8.Components : 1;

    /// <summary>Reads and validates the Section 21 sample and color metadata without loading the pixels.</summary>
    /// <param name="directory">The first directory of the seekable TIFF.</param>
    /// <param name="size">The stored page dimensions.</param>
    /// <param name="scratch">Reusable directory field storage.</param>
    /// <param name="cancellationToken">Cancels metadata reads.</param>
    /// <returns>The decode layout.</returns>
    internal static async ValueTask<TiffStreamLumaChromaLayout> ReadAsync(
        TiffStreamDirectory directory,
        ImageSize size,
        Memory<byte> scratch,
        CancellationToken cancellationToken)
    {
        var (compression, predictor) = TiffStreamLayout.ReadCoding(directory);
        var (planar, reversed) = ReadOrder(directory);
        var grid = TiffStreamSegmentGrid.Read(directory, size, planar ? TiffRedGreenBlue8.Components : 1);
        var geometry = new TiffGeometry(size, grid.Width, grid.Height, grid.Tiled);
        ValidateTiles(geometry);
        await ReadSampleTypesAsync(directory, scratch, cancellationToken).ConfigureAwait(false);
        var sampling = ReadSampling(directory);
        var centered = TiffLumaChromaFormat.ValidatePlacement(sampling, directory.GetScalar(TiffStreamTag.LumaChromaPositioning, 1), geometry, planar, predictor);
        var matrix = await ReadMatrixAsync(directory, scratch, cancellationToken).ConfigureAwait(false);
        return new(grid, geometry, new(sampling, centered, matrix), new(compression, grid.Width, 0, reversed, 0, 0), planar, predictor);
    }

    /// <summary>Reads sample and bit order from the inline directory tags.</summary>
    /// <param name="directory">The selected directory.</param>
    /// <returns>The component arrangement and bit order.</returns>
    /// <exception cref="NotSupportedException">The component count, arrangement or bit order is invalid.</exception>
    private static SampleOrder ReadOrder(in TiffStreamDirectory directory)
    {
        const ulong AlternateOrder = 2;
        var planar = directory.GetScalar(TiffStreamTag.PlanarConfiguration, 1);
        var fill = directory.GetScalar(TiffStreamTag.FillOrder, 1);
        if (planar is not (1 or AlternateOrder) || fill is not (1 or AlternateOrder)
            || directory.GetScalar(TiffStreamTag.SamplesPerPixel, 1) != TiffRedGreenBlue8.Components
            || directory.FindField(TiffStreamTag.ExtraSamples).HasValue)
        {
            throw new NotSupportedException("TIFF YCbCr requires three components and a valid sample and bit order.");
        }

        return new(planar == AlternateOrder, fill == AlternateOrder);
    }

    /// <summary>Requires the same tile geometry as the memory TIFF reader.</summary>
    /// <param name="geometry">The uncompressed segment geometry.</param>
    /// <exception cref="InvalidDataException">The tile dimensions are not TIFF tile multiples.</exception>
    private static void ValidateTiles(TiffGeometry geometry)
    {
        if (geometry.Tiled && (!TiffGeometry.IsTileDimension((uint)geometry.Width) || !TiffGeometry.IsTileDimension((uint)geometry.Height)))
        {
            throw new InvalidDataException("TIFF tile dimensions must be positive multiples of 16.");
        }
    }

    /// <summary>Reads all sample widths and numeric formats in bulk.</summary>
    /// <param name="directory">The selected directory.</param>
    /// <param name="scratch">Space for one metadata array.</param>
    /// <param name="cancellationToken">Cancels field reads.</param>
    /// <returns>The pending validation.</returns>
    /// <exception cref="NotSupportedException">A sample is not an unsigned eight-bit value.</exception>
    private static async ValueTask ReadSampleTypesAsync(TiffStreamDirectory directory, Memory<byte> scratch, CancellationToken cancellationToken)
    {
        var values = scratch[..(TiffRedGreenBlue8.Components * sizeof(ushort))];
        var depths = await directory.ReadValuesAsync(TiffStreamTag.BitsPerSample, TiffFieldType.Short, values, cancellationToken).ConfigureAwait(false);
        if (!Uniform(directory.Header, depths.Span, TiffSampleLayout.ByteBits))
        {
            throw new NotSupportedException("TIFF YCbCr requires an eight-bit width for every component.");
        }

        var types = await directory.ReadValuesAsync(TiffStreamTag.SampleFormat, TiffFieldType.Short, values, cancellationToken).ConfigureAwait(false);
        if (!types.IsEmpty && !Uniform(directory.Header, types.Span, TiffSampleLayout.UnsignedInteger))
        {
            throw new NotSupportedException("TIFF YCbCr requires unsigned components.");
        }
    }

    /// <summary>Checks an explicit three-component SHORT field.</summary>
    /// <param name="header">The file's byte order.</param>
    /// <param name="values">The encoded fields, or empty when omitted.</param>
    /// <param name="expected">The required channel value.</param>
    /// <returns>Whether every channel matches.</returns>
    private static bool Uniform(TiffDirectoryHeader header, ReadOnlySpan<byte> values, uint expected)
    {
        if (values.IsEmpty)
        {
            return false;
        }

        for (var offset = 0; offset < values.Length; offset += sizeof(ushort))
        {
            if (header.ReadUInt16(values[offset..]) != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the pair of SHORTs stored inline by both TIFF layouts.</summary>
    /// <param name="directory">The selected directory.</param>
    /// <returns>The declared factors or the 2-by-2 default.</returns>
    /// <exception cref="InvalidDataException">The subsampling field is not a pair of SHORTs.</exception>
    private static ImageSize ReadSampling(in TiffStreamDirectory directory)
    {
        if (directory.FindField(TiffStreamTag.LumaChromaSubsampling) is not { } field)
        {
            return new(TiffLumaChromaFormat.DefaultSampling, TiffLumaChromaFormat.DefaultSampling);
        }

        const uint Factors = 2;
        if (field.Entry.FieldType != TiffFieldType.Short || field.Entry.Count != Factors)
        {
            throw new InvalidDataException("TIFF YCbCrSubSampling requires two SHORT values.");
        }

        var values = directory.Entries.Span[field.InlineOffset..];
        return TiffLumaChromaFormat.ReadSampling(directory.Header.ReadUInt16(values), directory.Header.ReadUInt16(values[sizeof(ushort)..]));
    }

    /// <summary>Loads the rational coding metadata and applies the shared color transform.</summary>
    /// <param name="directory">The selected directory.</param>
    /// <param name="scratch">Separate space for each rational array.</param>
    /// <param name="cancellationToken">Cancels field reads.</param>
    /// <returns>The luma-chroma-to-red-green-blue matrix.</returns>
    private static async ValueTask<TiffLumaChromaMatrix> ReadMatrixAsync(TiffStreamDirectory directory, Memory<byte> scratch, CancellationToken cancellationToken)
    {
        const int Coefficients = TiffRedGreenBlue8.Components * sizeof(ulong);
        var coefficients = await directory.ReadValuesAsync(TiffStreamTag.LumaChromaCoefficients, TiffFieldType.Rational, scratch[..Coefficients], cancellationToken)
            .ConfigureAwait(false);
        var codes = await directory.ReadValuesAsync(TiffStreamTag.ReferenceBlackWhite, TiffFieldType.Rational, scratch[Coefficients..], cancellationToken)
            .ConfigureAwait(false);
        return TiffLumaChromaMatrix.Read(directory.Header, coefficients.Span, codes.Span);
    }

    /// <summary>The order of bits and components in the file.</summary>
    /// <param name="Planar">Whether components have separate segments.</param>
    /// <param name="Reversed">Whether the least significant bit is stored first.</param>
    private readonly record struct SampleOrder(bool Planar, bool Reversed);
}
