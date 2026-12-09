// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.JpegXt;

/// <summary>Reconstructs JPEG XT Profile D half-float samples from eight-bit base indices.</summary>
internal static class JpegXtHighDynamicRange
{
    /// <summary>The length of a table over all eight-bit values.</summary>
    private const int Levels = byte.MaxValue + 1;

    /// <summary>The count of lookup destinations representable by a four-bit index.</summary>
    private const int TableDestinations = 16;

    /// <summary>The number of high dynamic range colour channels in the output.</summary>
    private const int ColorChannels = JpegXtRedGreenBlueAlpha.Blue + 1;

    /// <summary>Decodes the base JPEG, then applies the inverse tone mapping to each colour component.</summary>
    /// <param name="source">The JPEG codestream and its extensions.</param>
    /// <param name="destination">The packed RGBA half-float output.</param>
    /// <param name="extensions">The validated JPEG XT extensions.</param>
    /// <param name="header">The validated base frame.</param>
    /// <param name="cancellationToken">Cancels colour reconstruction.</param>
    /// <exception cref="NotSupportedException">The Profile D tone tables or half-float conversion are not specified.</exception>
    internal static void Decode(ReadOnlyMemory<byte> source, Span<Half> destination, JpegXtExtensions extensions, in JpegHeader header, CancellationToken cancellationToken)
    {
        var specification = JpegXtColorSpecification.Read(extensions.GetSingle(JpegXtBoxType.ColorSpecification, cancellationToken).Span, header, cancellationToken);
        if (!specification.HasHalfOutput || specification.BaseTableSelectors < 0)
        {
            throw new NotSupportedException("JPEG XT HDR requires explicit Profile D tone tables and half-float output.");
        }

        EnsureStraightAlpha(extensions, cancellationToken);
        Span<Half> lookup = stackalloc Half[ColorChannels * Levels];
        ReadLookup(extensions, header.Components, specification, lookup, cancellationToken);
        var length = header.Size.RedGreenBlueAlphaByteCount;
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var pixels = buffer.AsSpan(0, length);
            _ = JpegImage.Decode(source, pixels, cancellationToken);
            JpegXtAlpha.Apply(extensions, pixels, header.Size, cancellationToken);
            Convert(pixels, destination[..length], lookup, header.Size, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Checks that any alpha encoding can be applied before the colour lookup.</summary>
    /// <param name="extensions">The validated JPEG XT extensions.</param>
    /// <param name="cancellationToken">Cancels alpha specification parsing.</param>
    /// <exception cref="NotSupportedException">The high dynamic range image uses premultiplied alpha.</exception>
    private static void EnsureStraightAlpha(JpegXtExtensions extensions, CancellationToken cancellationToken)
    {
        var specification = extensions.GetSingle(JpegXtBoxType.AlphaSpecification, cancellationToken);
        var composition = JpegXtAlpha.ReadComposition(specification.Span, cancellationToken);
        if (composition.Mode is not (JpegXtAlphaMode.Straight or JpegXtAlphaMode.Opaque))
        {
            throw new NotSupportedException("JPEG XT HDR with premultiplied alpha is not supported.");
        }
    }

    /// <summary>Reads each channel's inverse tone mapping table into native half-float values.</summary>
    /// <param name="extensions">The validated JPEG XT boxes.</param>
    /// <param name="components">The number of base colour components.</param>
    /// <param name="specification">The colour table selectors.</param>
    /// <param name="lookup">The output tables in channel order.</param>
    /// <param name="cancellationToken">Cancels parsing between tables.</param>
    private static void ReadLookup(JpegXtExtensions extensions, int components, JpegXtColorSpecification specification, Span<Half> lookup, CancellationToken cancellationToken)
    {
        const int FirstShift = 12;
        const int NibbleBits = 4;
        const int NibbleMask = 0x0F;
        var tables = new ReadOnlyMemory<byte>[TableDestinations];
        extensions.ReadToneTables(tables, cancellationToken);
        for (var channel = 0; channel < ColorChannels; channel++)
        {
            var tableIdentifier = (specification.BaseTableSelectors >> (FirstShift - ((components == 1 ? 0 : channel) * NibbleBits))) & NibbleMask;
            FillLookup(tables[tableIdentifier].Span, lookup.Slice(channel * Levels, Levels), specification.ClampHalfOutput);
        }
    }

    /// <summary>Converts one 256-entry, 16-bit JPEG XT TONE table.</summary>
    /// <param name="source">The TONE box payload.</param>
    /// <param name="destination">The receiving lookup table.</param>
    /// <param name="clamp">Whether to clamp signed values to the finite binary16 range.</param>
    /// <exception cref="InvalidDataException">The table does not contain 256 sixteen-bit entries.</exception>
    private static void FillLookup(ReadOnlySpan<byte> source, Span<Half> destination, bool clamp)
    {
        const int ExtraBits = 8;
        const int NibbleMask = 0x0F;
        const int SignMagnitudeMask = 0x7FFF;
        const int MaximumFinite = 0x7BFF;
        const int MinimumFinite = -0x7C00;
        if (source.Length != 1 + (Levels * sizeof(ushort)) || (source[0] & NibbleMask) != ExtraBits)
        {
            throw new InvalidDataException("JPEG XT Profile D requires a 256-entry, 16-bit TONE box for each colour component.");
        }

        source = source[1..];
        for (var index = 0; index < destination.Length; index++)
        {
            var value = BinaryPrimitives.ReadInt16BigEndian(source[(index * sizeof(ushort))..]);
            var signed = clamp ? Math.Clamp((int)value, MinimumFinite, MaximumFinite) : value;

            // The merging domain orders negative samples as signed integers; binary16 stores sign and magnitude.
            var bits = signed < 0 ? signed ^ SignMagnitudeMask : signed;
            destination[index] = BitConverter.UInt16BitsToHalf(unchecked((ushort)bits));
        }
    }

    /// <summary>Applies the tables to packed base pixels, preserving linear alpha.</summary>
    /// <param name="source">The packed JPEG base pixels.</param>
    /// <param name="destination">The packed half-float pixels.</param>
    /// <param name="lookup">The inverse tone mapping tables in RGB order.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="cancellationToken">Cancels conversion between rows.</param>
    private static void Convert(ReadOnlySpan<byte> source, Span<Half> destination, ReadOnlySpan<Half> lookup, ImageSize size, CancellationToken cancellationToken)
    {
        var rowLength = size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < source.Length; row += rowLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ConvertRow(source.Slice(row, rowLength), destination.Slice(row, rowLength), lookup);
        }
    }

    /// <summary>Converts one row of base pixels to half-float RGBA.</summary>
    /// <param name="source">The packed base row.</param>
    /// <param name="destination">The packed half-float row.</param>
    /// <param name="lookup">The inverse tone mapping tables.</param>
    private static void ConvertRow(ReadOnlySpan<byte> source, Span<Half> destination, ReadOnlySpan<Half> lookup)
    {
        for (var pixel = 0; pixel < source.Length; pixel += ImageSize.PixelBytes)
        {
            destination[pixel + JpegXtRedGreenBlueAlpha.Red] = lookup[source[pixel + JpegXtRedGreenBlueAlpha.Red]];
            destination[pixel + JpegXtRedGreenBlueAlpha.Green] = lookup[Levels + source[pixel + JpegXtRedGreenBlueAlpha.Green]];
            destination[pixel + JpegXtRedGreenBlueAlpha.Blue] = lookup[(Levels * JpegXtRedGreenBlueAlpha.Blue) + source[pixel + JpegXtRedGreenBlueAlpha.Blue]];
            destination[pixel + JpegXtRedGreenBlueAlpha.Alpha] = (Half)(source[pixel + JpegXtRedGreenBlueAlpha.Alpha] * (1F / byte.MaxValue));
        }
    }
}
