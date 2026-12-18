// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes and composes generic direct regions.</summary>
internal static class GenericRegions
{
    /// <summary>The largest external composition operator.</summary>
    internal const byte Replace = 0x04;

    /// <summary>The flag enabling typical-line prediction.</summary>
    private const byte TypicalPrediction = 0x08;

    /// <summary>The reserved generic region flags (T.88 §7.4.6.2).</summary>
    private const byte ReservedFlags = 0xE0;

    /// <summary>The mask marking cancellation checks within a long row.</summary>
    private const int CancellationIntervalMask = 0xFFF;

    /// <summary>Decodes a generic region into a rented packed bitmap.</summary>
    /// <param name="payload">The segment payload.</param>
    /// <param name="streamingLength">True if the payload ends with a row count.</param>
    /// <param name="region">The parsed and validated region header.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded bitmap and its rental.</returns>
    internal static RegionBitmap Decode(ReadOnlySpan<byte> payload, bool streamingLength, GenericRegion region, CancellationToken cancellationToken)
    {
        var bitmap = RegionBitmap.Rent(region);
        if (bitmap.Length == 0)
        {
            return bitmap;
        }

        try
        {
            DecodeInto(payload, streamingLength, region, bitmap.Pixels, cancellationToken);
            return bitmap;
        }
        catch
        {
            bitmap.Release();
            throw;
        }
    }

    /// <summary>Reads generic coding flags without applying them to other region types.</summary>
    /// <param name="payload">The generic segment payload.</param>
    /// <param name="streamingLength">True if the payload ends with a row count.</param>
    /// <param name="page">The page's dimensions and composition rules.</param>
    /// <returns>The validated region information.</returns>
    internal static GenericRegion ReadGenericHeader(ReadOnlySpan<byte> payload, bool streamingLength, PageInformation page)
    {
        var region = ReadHeader(payload, streamingLength, page, replaceRequired: false);
        ValidateFlags(region.Flags);
        return region;
    }

    /// <summary>Reconstructs a complete region directly in packed output storage.</summary>
    /// <param name="payload">The generic segment payload.</param>
    /// <param name="streamingLength">True if the payload ends with a row count.</param>
    /// <param name="region">The parsed and validated region header.</param>
    /// <param name="bitmap">The full-size packed region destination.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodeInto(ReadOnlySpan<byte> payload, bool streamingLength, GenericRegion region, Span<byte> bitmap, CancellationToken cancellationToken)
    {
        var entropyEnd = streamingLength ? payload.Length - sizeof(uint) : payload.Length;
        ReadBitmap(payload[SegmentPayloads.GenericHeaderLength..entropyEnd], region, bitmap, streamingLength, cancellationToken);
    }

    /// <summary>Reads a region's rectangle, composition and first encoding flags byte.</summary>
    /// <param name="data">The complete region payload.</param>
    /// <param name="streamingLength">True if the payload ends with an actual row count.</param>
    /// <param name="page">The page's composition rules.</param>
    /// <param name="replaceRequired">Whether a refinement applies directly to the page.</param>
    /// <returns>The validated generic region header.</returns>
    /// <exception cref="InvalidDataException">The region header is incomplete or has an invalid size or operator.</exception>
    internal static GenericRegion ReadHeader(ReadOnlySpan<byte> data, bool streamingLength, PageInformation page, bool replaceRequired)
    {
        const int YOffset = sizeof(uint) * 3;
        const int OperationOffset = YOffset + sizeof(uint);
        if (data.Length < SegmentPayloads.GenericHeaderLength)
        {
            throw new InvalidDataException("The JBIG2 generic region header is truncated.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(data);
        var height = BinaryPrimitives.ReadUInt32BigEndian(streamingLength ? data[^sizeof(uint)..] : data[sizeof(uint)..]);
        if (width is 0 or > int.MaxValue || height > int.MaxValue || (height == 0 && !streamingLength))
        {
            throw new InvalidDataException("The JBIG2 generic region dimensions are invalid.");
        }

        ValidateWithinPage(width, height, page);
        var operation = data[OperationOffset];
        ValidateOperation(operation, page, replaceRequired);
        var flags = data[SegmentPayloads.GenericFlagsOffset];

        return new(
            new((int)width, (int)height),
            BinaryPrimitives.ReadUInt32BigEndian(data[sizeof(ulong)..]),
            BinaryPrimitives.ReadUInt32BigEndian(data[YOffset..]),
            operation,
            flags);
    }

    /// <summary>Reads all rows, keeping a typical-line flag across row boundaries.</summary>
    /// <param name="decoder">The arithmetic data positioned at the first generic pixel decision.</param>
    /// <param name="offsets">The prepared context neighbourhood.</param>
    /// <param name="typicalContext">The typical-line context index, or -1 to disable prediction.</param>
    /// <param name="size">The region size.</param>
    /// <param name="bitmap">The packed region pixels.</param>
    /// <param name="states">The zeroed arithmetic probability states.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void DecodeArithmetic(
        scoped ref ArithmeticDecoder decoder,
        scoped ReadOnlySpan<short> offsets,
        int typicalContext,
        ImageSize size,
        scoped Span<byte> bitmap,
        scoped Span<byte> states,
        CancellationToken cancellationToken) => DecodeArithmetic(ref decoder, new GenericRegionsArithmeticTemplate(offsets, []), typicalContext, size, bitmap, states, cancellationToken);

    /// <summary>Decodes arithmetic rows, optionally forcing the skipped pixels in T.88 Table C.4 to zero.</summary>
    /// <param name="decoder">The shared arithmetic stream at the first pixel.</param>
    /// <param name="template">The context coordinates and optional skip bitmap.</param>
    /// <param name="typicalContext">The typical-line context, or negative one to disable prediction.</param>
    /// <param name="size">The region size.</param>
    /// <param name="bitmap">The cleared packed destination.</param>
    /// <param name="states">The arithmetic probability states, shared across all halftone bitplanes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodeArithmetic(
        scoped ref ArithmeticDecoder decoder,
        scoped GenericRegionsArithmeticTemplate template,
        int typicalContext,
        ImageSize size,
        scoped Span<byte> bitmap,
        scoped Span<byte> states,
        CancellationToken cancellationToken)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        var typical = 0;
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (typicalContext >= 0)
            {
                typical ^= decoder.ReadBit(ref states[typicalContext]);
            }

            if (typical == 0)
            {
                ReadRow(ref decoder, template, size, row, bitmap, states, cancellationToken);
            }
            else if (row != 0)
            {
                bitmap.Slice((row - 1) * stride, stride).CopyTo(bitmap[(row * stride)..]);
            }
        }
    }

    /// <summary>Rejects a region whose declared size exceeds its page.</summary>
    /// <param name="width">The declared region width.</param>
    /// <param name="height">The declared region height.</param>
    /// <param name="page">The page's dimensions and stripe height.</param>
    /// <exception cref="InvalidDataException">The region is wider or taller than the page, or than a stripe of an unknown-height page.</exception>
    private static void ValidateWithinPage(uint width, uint height, PageInformation page)
    {
        // Arithmetic decoding must visit every declared pixel, so a region larger than its page lets a few damaged
        // bytes drive gigapixels of work. A page of unknown height has already been resolved from its stripes.
        if (width > page.Size.Width || height > page.Size.Height)
        {
            throw new InvalidDataException("The JBIG2 region is larger than its page.");
        }
    }

    /// <summary>Validates a region's requested composition operator.</summary>
    /// <param name="operation">The operator requested by the region.</param>
    /// <param name="page">The associated page information.</param>
    /// <param name="replaceRequired">Whether a refinement applies directly to the page.</param>
    /// <exception cref="InvalidDataException">The operator is invalid or not permitted by the page.</exception>
    private static void ValidateOperation(byte operation, PageInformation page, bool replaceRequired)
    {
        var valid = replaceRequired
            ? operation == Replace
            : operation <= Replace && (page.AllowCombinationOverride || operation == page.Combination);
        if (!valid)
        {
            throw new InvalidDataException("The JBIG2 region combination operator is invalid for its page.");
        }
    }

    /// <summary>Rejects unsupported generic region extension flags.</summary>
    /// <param name="flags">The encoding flags.</param>
    /// <exception cref="NotSupportedException">The region uses unsupported encoding flags.</exception>
    private static void ValidateFlags(byte flags)
    {
        if ((flags & ReservedFlags) != 0)
        {
            throw new NotSupportedException("The JBIG2 generic region uses unsupported encoding flags.");
        }
    }

    /// <summary>Decodes the generic region's arithmetic or doubly modified read bitmap.</summary>
    /// <param name="data">The adaptive offsets and entropy payload.</param>
    /// <param name="region">The generic region header.</param>
    /// <param name="bitmap">The packed output.</param>
    /// <param name="streamingLength">True when the doubly modified read end-of-block marker is required.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The adaptive offset bytes are truncated.</exception>
    private static void ReadBitmap(ReadOnlySpan<byte> data, GenericRegion region, Span<byte> bitmap, bool streamingLength, CancellationToken cancellationToken)
    {
        if ((region.Flags & SegmentPayloads.ModifiedModifiedReadFlag) != 0)
        {
            ReadModifiedModifiedRead(data, region, bitmap, streamingLength, cancellationToken);
            return;
        }

        bitmap.Clear();
        var templateBytes = SegmentPayloads.GetTemplateBytes(region.Flags);
        if (data.Length < templateBytes)
        {
            throw new InvalidDataException("The JBIG2 generic region adaptive offsets are truncated.");
        }

        var template = (region.Flags >> 1) & SegmentPayloads.TemplateMask;
        Span<short> offsets = stackalloc short[GenericTemplate.MaximumPixels * sizeof(ushort)];
        var adaptive = data[..templateBytes];
        var count = templateBytes == SegmentPayloads.ExtendedTemplateBytes
            ? GenericTemplate.PrepareExtended(adaptive, offsets)
            : GenericTemplate.Prepare(template, adaptive, offsets);
        var contexts = ArrayPool<byte>.Shared.Rent(1 << count);
        try
        {
            var states = contexts.AsSpan(0, 1 << count);
            states.Clear();
            var typicalContext = (region.Flags & TypicalPrediction) == 0 ? -1 : GenericTemplate.GetTypicalContext(template);
            var decoder = new ArithmeticDecoder(data[templateBytes..]);
            DecodeArithmetic(ref decoder, offsets[..(count * sizeof(ushort))], typicalContext, region.Size, bitmap, states, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(contexts);
        }
    }

    /// <summary>Reads doubly modified read and verifies the end-of-block marker if the encoder omitted the data length.</summary>
    /// <param name="data">The entropy payload, including the streaming marker if applicable.</param>
    /// <param name="region">The generic region header.</param>
    /// <param name="bitmap">The packed output.</param>
    /// <param name="streamingLength">True when the doubly modified read end-of-block marker is required.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">A doubly modified read region uses a nonzero template or its terminator does not follow its end-of-block marker.</exception>
    private static void ReadModifiedModifiedRead(ReadOnlySpan<byte> data, GenericRegion region, Span<byte> bitmap, bool streamingLength, CancellationToken cancellationToken)
    {
        if (((region.Flags >> 1) & SegmentPayloads.TemplateMask) != 0)
        {
            throw new InvalidDataException("A JBIG2 MMR region cannot use an arithmetic template.");
        }

        var modifiedModifiedReadLength = streamingLength ? data.Length - sizeof(ushort) : data.Length;
        var consumed = CcittFax.DecodeModifiedModifiedRead(data[..modifiedModifiedReadLength], bitmap, region.Size, streamingLength, cancellationToken);
        if (streamingLength && consumed != modifiedModifiedReadLength)
        {
            throw new InvalidDataException("The JBIG2 MMR terminator does not follow its end-of-block marker.");
        }
    }

    /// <summary>Decodes an explicitly coded row.</summary>
    /// <param name="decoder">The arithmetic decoder.</param>
    /// <param name="template">The prepared context neighbourhood and optional skip bitmap.</param>
    /// <param name="size">The bitmap dimensions.</param>
    /// <param name="row">The row index.</param>
    /// <param name="bitmap">The packed bitmap.</param>
    /// <param name="states">The arithmetic probability states.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void ReadRow(
        scoped ref ArithmeticDecoder decoder,
        scoped GenericRegionsArithmeticTemplate template,
        ImageSize size,
        int row,
        scoped Span<byte> bitmap,
        scoped Span<byte> states,
        CancellationToken cancellationToken)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        var rowStart = row * stride;
        var output = bitmap.Slice(rowStart, stride);
        var skip = template.Skip.IsEmpty ? default : template.Skip.Slice(rowStart, stride);
        Span<GenericTemplateContextPixel> pixels = stackalloc GenericTemplateContextPixel[GenericTemplate.MaximumPixels];
        var run = GenericTemplate.PrepareRow(template.Offsets, size.Width, stride, row, pixels);
        var active = pixels[..run.Count];
        for (var column = 0; column < size.Width; column++)
        {
            if ((column & CancellationIntervalMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (!skip.IsEmpty && BilevelBitmap.Get(skip, stride, column, 0) != 0)
            {
                continue;
            }

            var context = (uint)(column - run.First) < (uint)run.Width
                ? GenericTemplate.ReadInterior(active, bitmap, column)
                : GenericTemplate.ReadContext(template.Offsets, bitmap, size.Width, stride, column, row);
            BilevelBitmap.Set(output, column, decoder.ReadBit(ref states[context]));
        }
    }
}
