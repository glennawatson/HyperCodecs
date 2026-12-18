// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Reads PDF fax scan lines using the common T.4 and T.6 row decoders.</summary>
internal static class CcittPdfFaxDecoder
{
    /// <summary>The two line synchronization codes in T.6 EOFB.</summary>
    private const int Group4EndCodes = 2;

    /// <summary>The six line synchronization codes in T.4 RTC.</summary>
    private const int Group3EndCodes = 6;

    /// <summary>Decodes complete rows up to the caller's raster height.</summary>
    /// <param name="source">The CCITTFaxDecode stream bytes.</param>
    /// <param name="destination">The packed row destination, separate from the coded stream.</param>
    /// <param name="options">The PDF framing, sample polarity and destination size.</param>
    /// <param name="mode">The permitted marker and damaged-row recovery.</param>
    /// <param name="cancellationToken">Cancels decoding and row writes.</param>
    /// <returns>The number of decoded rows.</returns>
    /// <exception cref="ArgumentException">The decoded byte range overlaps the encoded stream.</exception>
    /// <exception cref="InvalidDataException">A required marker is missing, or an encoded row is incomplete.</exception>
    internal static int Decode(ReadOnlySpan<byte> source, Span<byte> destination, in CcittPdfFaxOptions options, CcittPdfFaxReadMode mode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegative(options.DamagedRowsBeforeError);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)CcittPdfFaxReadMode.Compatible);
        var length = options.PackedByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        var pixels = destination[..length];
        if (source.Overlaps(pixels))
        {
            throw new ArgumentException("The PDF fax destination overlaps its encoded stream.", nameof(destination));
        }

        var bits = new FaxBits(source, false, cancellationToken);
        if (mode == CcittPdfFaxReadMode.Compatible)
        {
            var rows = DecodeCompatibleRows(bits, pixels, options);
            FillMissingRows(pixels, rows, options, cancellationToken);
            return rows;
        }

        return options.DamagedRowsBeforeError != 0 && options.EndOfLine && options.EncodingScheme >= 0
            ? DecodeRecoverableRows(bits, pixels, options)
            : DecodeRows(bits, pixels, options);
    }

    /// <summary>Fits the encoded fax scan lines into a separate visible raster, allowing missing markers.</summary>
    /// <param name="source">The encoded PDF fax stream.</param>
    /// <param name="destination">Receives all the visible raster rows.</param>
    /// <param name="options">The encoded layout, framing and output polarity.</param>
    /// <param name="rasterSize">The visible image dimensions.</param>
    /// <param name="token">Cancels decoding and padding.</param>
    /// <returns>The number of rows read or recovered before the trailing white fill.</returns>
    /// <exception cref="ArgumentException">The destination overlaps the coded stream.</exception>
    internal static int DecodeRaster(ReadOnlySpan<byte> source, Span<byte> destination, in CcittPdfFaxOptions options, ImageSize rasterSize, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Size.Height);
        ArgumentOutOfRangeException.ThrowIfNegative(options.DamagedRowsBeforeError);
        var raster = options with { Size = rasterSize };
        var length = raster.PackedByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        var output = destination[..length];
        if (source.Overlaps(output))
        {
            throw new ArgumentException("The PDF fax destination overlaps its encoded stream.", nameof(destination));
        }

        var coding = options with { Size = new(options.Size.Width, Math.Min(options.Size.Height, rasterSize.Height)) };
        var bits = new FaxBits(source, false, token);
        var decoded = coding.Size.Width == rasterSize.Width
            ? DecodeCompatibleRows(bits, output, coding)
            : DecodeProjectedRows(bits, output, coding, rasterSize);
        FillMissingRows(output, decoded, raster, token);
        return decoded;
    }

    /// <summary>Decodes to rolling reference rows when the visible raster has a different width.</summary>
    /// <param name="bits">The encoded stream reader.</param>
    /// <param name="output">The visible raster.</param>
    /// <param name="coding">The encoded layout and row limit.</param>
    /// <param name="rasterSize">The visible raster geometry.</param>
    /// <returns>The number of decoded rows.</returns>
    private static int DecodeProjectedRows(scoped FaxBits bits, scoped Span<byte> output, in CcittPdfFaxOptions coding, ImageSize rasterSize)
    {
        var stride = coding.Layout.RowBytes;
        var targetStride = ImageSize.BilevelRowBytes(rasterSize.Width);
        var rental = ArrayPool<byte>.Shared.Rent(stride + stride);
        try
        {
            var current = rental.AsSpan(0, stride);
            var previous = Span<byte>.Empty;
            FaxLiteral? literal = null;
            var previousDamaged = false;
            for (var row = 0; row < coding.Size.Height; row++)
            {
                bits.CancellationToken.ThrowIfCancellationRequested();
                var status = DecodeCompatibleRow(ref bits, new(current, previous), coding, ref previousDamaged, ref literal);
                if (status == CcittPdfCompatibleRow.End)
                {
                    return row;
                }

                CopyProjectedRow(current, output.Slice(row * targetStride, targetStride), coding.Size.Width, rasterSize.Width, coding.BlackIsOne);
                if (status == CcittPdfCompatibleRow.Partial)
                {
                    return row + 1;
                }

                previous = current;
                current = rental.AsSpan((row & 1) == 0 ? stride : 0, stride);
            }

            return coding.Size.Height;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rental);
        }
    }

    /// <summary>Copies the visible prefix of a scan line and supplies white extension samples.</summary>
    /// <param name="source">The packed encoded-width line.</param>
    /// <param name="target">The packed visible-width line.</param>
    /// <param name="sourceWidth">The source line's width in pixels.</param>
    /// <param name="targetWidth">The visible line's width in pixels.</param>
    /// <param name="blackIsOne">Whether a set sample bit represents black.</param>
    private static void CopyProjectedRow(ReadOnlySpan<byte> source, Span<byte> target, int sourceWidth, int targetWidth, bool blackIsOne)
    {
        var sharedWidth = Math.Min(sourceWidth, targetWidth);
        var fullBytes = sharedWidth / FaxBits.BitsPerByte;
        source[..fullBytes].CopyTo(target);
        target[fullBytes..].Fill(blackIsOne ? (byte)0 : byte.MaxValue);
        var partial = sharedWidth & FaxBits.ByteMask;
        if (partial != 0)
        {
            var mask = (byte)(byte.MaxValue << (FaxBits.BitsPerByte - partial));
            target[fullBytes] = (byte)((source[fullBytes] & mask) | (target[fullBytes] & ~mask));
        }

        target[^1] &= (byte)(byte.MaxValue << ((-targetWidth) & FaxBits.ByteMask));
    }

    /// <summary>Reconstructs each row directly in the requested polarity so it can serve as the next reference.</summary>
    /// <param name="bits">The coded stream reader.</param>
    /// <param name="pixels">The exact packed raster span.</param>
    /// <param name="options">The layout and line framing rules.</param>
    /// <returns>The number of complete rows recovered.</returns>
    private static int DecodeRows(scoped FaxBits bits, scoped Span<byte> pixels, in CcittPdfFaxOptions options)
    {
        var stride = options.Layout.RowBytes;
        FaxLiteral? literal = null;
        for (var row = 0; row < options.Size.Height; row++)
        {
            bits.CancellationToken.ThrowIfCancellationRequested();
            if (!literal.HasValue)
            {
                FaxReadErrors.ThrowIfError(TryStartRow(ref bits, options, out var follows));
                if (!follows)
                {
                    return row;
                }
            }

            FaxReadErrors.ThrowIfError(TryDecodeSamples(ref bits, FaxPdfRows.At(pixels, stride, row), options, ref literal, false));
        }

        FinishRows(ref bits, literal, options, delimiterConsumed: false);
        return options.Size.Height;
    }

    /// <summary>Decodes Group 3 rows with the optional recovery permitted by ISO 32000-2 §7.4.6 Table 11.</summary>
    /// <param name="bits">The coded stream reader.</param>
    /// <param name="pixels">The exact packed raster span.</param>
    /// <param name="options">The layout and error budget.</param>
    /// <returns>The number of decoded or substituted rows.</returns>
    private static int DecodeRecoverableRows(scoped FaxBits bits, scoped Span<byte> pixels, in CcittPdfFaxOptions options)
    {
        var stride = options.Layout.RowBytes;
        var recovery = new Recovery(options.DamagedRowsBeforeError, false);
        for (var row = 0; row < options.Size.Height; row++)
        {
            bits.CancellationToken.ThrowIfCancellationRequested();
            if (!TryDecodeRecoverableRow(ref bits, pixels, options, stride, row, ref recovery))
            {
                return row;
            }
        }

        FinishRows(ref bits, null, options, recovery.PreviousDamaged);
        return options.Size.Height;
    }

    /// <summary>Reads a marked row, replacing it only after recovering a complete next delimiter.</summary>
    /// <param name="bits">The reader positioned at the row's delimiter or after a recovered delimiter.</param>
    /// <param name="pixels">The packed destination.</param>
    /// <param name="options">The Group 3 PDF framing and polarity.</param>
    /// <param name="stride">The bytes per row.</param>
    /// <param name="row">The current row index.</param>
    /// <param name="recovery">The remaining recovery budget and prior row status.</param>
    /// <returns>False for the end of the block, or true for a decoded or substituted row.</returns>
    private static bool TryDecodeRecoverableRow(
        scoped ref FaxBits bits,
        Span<byte> pixels,
        in CcittPdfFaxOptions options,
        int stride,
        int row,
        ref Recovery recovery)
    {
        var lines = FaxPdfRows.At(pixels, stride, row);
        var checkpoint = bits;
        var error = BeginRecoverableRow(ref bits, options, recovery.PreviousDamaged, out var follows);
        if (error == FaxReadError.None)
        {
            if (!follows)
            {
                return false;
            }

            // A malformed code can consume part of the next EOL before it fails. Search from the row payload start.
            checkpoint = bits;
            FaxLiteral? literal = null;
            error = TryDecodeSamples(ref bits, lines, options, ref literal, false);
        }

        if (error == FaxReadError.None)
        {
            recovery = recovery with { PreviousDamaged = false };
            return true;
        }

        if (recovery.Remaining == 0 || !checkpoint.TrySeekEndOfLine())
        {
            FaxReadErrors.Throw(error);
        }

        Substitute(lines, options, recovery.PreviousDamaged);
        recovery = new(recovery.Remaining - 1, true);
        bits = checkpoint;
        return true;
    }

    /// <summary>Reconstructs the available raster, accepting missing ending markers and damaged rows.</summary>
    /// <param name="bits">The coded stream reader.</param>
    /// <param name="pixels">The exact packed raster span.</param>
    /// <param name="options">The raster and line framing controls.</param>
    /// <returns>The number of complete, substituted or partial rows, excluding trailing fill.</returns>
    private static int DecodeCompatibleRows(scoped FaxBits bits, scoped Span<byte> pixels, in CcittPdfFaxOptions options)
    {
        var stride = options.Layout.RowBytes;
        var previousDamaged = false;
        FaxLiteral? literal = null;
        for (var row = 0; row < options.Size.Height; row++)
        {
            bits.CancellationToken.ThrowIfCancellationRequested();
            var status = DecodeCompatibleRow(ref bits, FaxPdfRows.At(pixels, stride, row), options, ref previousDamaged, ref literal);
            if (status != CcittPdfCompatibleRow.Complete)
            {
                return status == CcittPdfCompatibleRow.Partial ? row + 1 : row;
            }
        }

        return options.Size.Height;
    }

    /// <summary>Decodes an available row and attempts to find a later Group 3 delimiter after damage.</summary>
    /// <param name="bits">The coded stream reader.</param>
    /// <param name="lines">The current and preceding scan lines.</param>
    /// <param name="options">The raster and line framing controls.</param>
    /// <param name="previousDamaged">Whether the preceding row was substituted.</param>
    /// <param name="literal">The T.6 uncompressed code, if one crosses a row boundary.</param>
    /// <returns>Whether this row completed, partially decoded, or did not start.</returns>
    private static CcittPdfCompatibleRow DecodeCompatibleRow(
        scoped ref FaxBits bits,
        FaxPdfRows lines,
        in CcittPdfFaxOptions options,
        ref bool previousDamaged,
        ref FaxLiteral? literal)
    {
        var marked = previousDamaged;
        if (!literal.HasValue && !BeginCompatibleRow(ref bits, options, ref marked))
        {
            return CcittPdfCompatibleRow.End;
        }

        var checkpoint = bits;
        if (TryDecodeSamples(ref bits, lines, options, ref literal, true) == FaxReadError.None)
        {
            previousDamaged = false;
            return CcittPdfCompatibleRow.Complete;
        }

        if (options.EncodingScheme >= 0 && (marked || options.EndOfLine) && checkpoint.TrySeekEndOfLine())
        {
            Substitute(lines, options, previousDamaged);
            bits = checkpoint;
            literal = null;
            previousDamaged = true;
            return CcittPdfCompatibleRow.Complete;
        }

        return CcittPdfCompatibleRow.Partial;
    }

    /// <summary>Starts a scan line without requiring a declared line or block ending marker.</summary>
    /// <param name="bits">The reader after the previous row.</param>
    /// <param name="options">The row framing controls.</param>
    /// <param name="marked">Whether recovery consumed the delimiter, set also when a new one is read.</param>
    /// <returns>Whether another row is available.</returns>
    private static bool BeginCompatibleRow(scoped ref FaxBits bits, in CcittPdfFaxOptions options, ref bool marked)
    {
        if (!marked)
        {
            marked = ReadSignal(ref bits, options.EncodedByteAlign, options.EndOfLine);
        }

        return (!marked || !TryFinishBlock(ref bits, options)) && !bits.IsAtEnd();
    }

    /// <summary>Fills any trailing rows with white in the requested sample polarity.</summary>
    /// <param name="pixels">The entire target raster.</param>
    /// <param name="start">The first missing row.</param>
    /// <param name="options">The raster geometry and polarity.</param>
    /// <param name="token">Cancels filling.</param>
    private static void FillMissingRows(Span<byte> pixels, int start, in CcittPdfFaxOptions options, CancellationToken token)
    {
        var stride = options.Layout.RowBytes;
        for (var row = start; row < options.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var line = new FaxScanLine(pixels.Slice(row * stride, stride), options.Size.Width, options.BlackIsOne);
            line.WriteRun(options.Size.Width);
        }
    }

    /// <summary>Starts the next row or tests whether the delimiter found by recovery belongs to RTC.</summary>
    /// <param name="bits">The current bit reader.</param>
    /// <param name="options">The Group 3 framing controls.</param>
    /// <param name="delimiterConsumed">Whether recovery already consumed a synchronization code.</param>
    /// <param name="follows">Receives whether a new row follows.</param>
    /// <returns>The result of reading the line framing.</returns>
    private static FaxReadError BeginRecoverableRow(scoped ref FaxBits bits, in CcittPdfFaxOptions options, bool delimiterConsumed, out bool follows)
    {
        if (!delimiterConsumed)
        {
            return TryStartRow(ref bits, options, out follows);
        }

        follows = !options.EndOfBlock || !TryFinishBlock(ref bits, options);
        return FaxReadError.None;
    }

    /// <summary>Decodes a row directly into the reference raster after its delimiter.</summary>
    /// <param name="bits">The reader ahead of a mode tag or sample code.</param>
    /// <param name="lines">The current and preceding scan lines.</param>
    /// <param name="options">The fax coding scheme, geometry and polarity.</param>
    /// <param name="literal">The uncompressed state, which can cross Group 4 rows.</param>
    /// <param name="compatible">Whether to accept a two-dimensional first row and retain a partial row.</param>
    /// <returns>The result of decoding the row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FaxReadError TryDecodeSamples(scoped ref FaxBits bits, FaxPdfRows lines, in CcittPdfFaxOptions options, ref FaxLiteral? literal, bool compatible)
    {
        var group4 = options.EncodingScheme < 0;
        var twoDimensional = group4;
        var error = options.EncodingScheme > 0 ? CcittFax.TryReadGroup3Tag(ref bits, lines.Previous.IsEmpty && !compatible, out twoDimensional) : FaxReadError.None;
        var reference = twoDimensional ? new FaxReferenceLine(lines.Previous, options.Size.Width, options.BlackIsOne, bits.CancellationToken) : default;
        var line = new FaxScanLine(lines.Current, options.Size.Width, options.BlackIsOne);
        if (error == FaxReadError.None)
        {
            error = CcittFax.TryDecodePdfRow(ref bits, ref line, ref reference, ref literal, twoDimensional, group4);
        }

        if (error != FaxReadError.None && compatible)
        {
            line.WriteSamples(line.Remaining, false);
        }

        return error;
    }

    /// <summary>Copies the preceding good row, or substitutes white after a bad row or at the beginning.</summary>
    /// <param name="lines">The current and preceding scan lines.</param>
    /// <param name="options">The raster width and sample polarity.</param>
    /// <param name="previousDamaged">Whether the preceding row was also damaged.</param>
    private static void Substitute(scoped FaxPdfRows lines, in CcittPdfFaxOptions options, bool previousDamaged)
    {
        if (!lines.Previous.IsEmpty && !previousDamaged)
        {
            lines.Previous.CopyTo(lines.Current);
            return;
        }

        var white = new FaxScanLine(lines.Current, options.Size.Width, options.BlackIsOne);
        white.WriteRun(options.Size.Width);
    }

    /// <summary>Finishes a pending literal and validates a marker after the final permitted row.</summary>
    /// <param name="bits">The reader after the supported rows.</param>
    /// <param name="literal">The current uncompressed code, if any.</param>
    /// <param name="options">The end-of-block signalling rules.</param>
    /// <param name="delimiterConsumed">Whether recovery consumed the first marker of a possible RTC.</param>
    /// <exception cref="InvalidDataException">The declared raster ends before a required block marker.</exception>
    private static void FinishRows(scoped ref FaxBits bits, FaxLiteral? literal, in CcittPdfFaxOptions options, bool delimiterConsumed)
    {
        if (literal is { } pending)
        {
            FaxReadErrors.ThrowIfError(FaxLiteralCodes.TryFinishLiteral(ref bits, pending));
        }

        if (options.EndOfBlock && ((!delimiterConsumed && !ReadSignal(ref bits, options.EncodedByteAlign, options.EndOfLine)) || !TryFinishBlock(ref bits, options)))
        {
            throw new InvalidDataException("The PDF fax block exceeds its raster or lacks the declared end marker.");
        }
    }

    /// <summary>Distinguishes an optional row delimiter from the entire end-of-block pattern.</summary>
    /// <param name="bits">The reader after the preceding row.</param>
    /// <param name="options">The PDF framing controls.</param>
    /// <param name="follows">Receives whether a new raster row follows.</param>
    /// <returns>The result of reading the line framing.</returns>
    private static FaxReadError TryStartRow(scoped ref FaxBits bits, in CcittPdfFaxOptions options, out bool follows)
    {
        follows = false;
        var delimiter = ReadSignal(ref bits, options.EncodedByteAlign, options.EndOfLine);
        if (delimiter && options.EndOfBlock && TryFinishBlock(ref bits, options))
        {
            return FaxReadError.None;
        }

        if (!options.EndOfBlock && bits.IsAtEnd())
        {
            bits.Align();
            return FaxReadError.None;
        }

        follows = true;
        return delimiter ? FaxReadError.None : ValidateUnmarkedRow(bits.IsAligned, options);
    }

    /// <summary>Checks framing when no optional end-of-line marker was found.</summary>
    /// <param name="aligned">Whether the next code starts at a byte boundary.</param>
    /// <param name="options">The PDF row framing controls.</param>
    /// <returns>The outcome of checking the required marker and fill.</returns>
    private static FaxReadError ValidateUnmarkedRow(bool aligned, in CcittPdfFaxOptions options)
    {
        if (options.EndOfLine)
        {
            return FaxReadError.MissingEndOfLine;
        }

        return options.EncodedByteAlign && !aligned ? FaxReadError.InvalidPadding : FaxReadError.None;
    }

    /// <summary>Accepts a line marker around the requested byte boundary.</summary>
    /// <param name="bits">The current fax reader.</param>
    /// <param name="align">Whether lines use byte alignment.</param>
    /// <param name="required">Whether the filter requires a marker.</param>
    /// <returns>Whether an EOL was found.</returns>
    private static bool ReadSignal(scoped ref FaxBits bits, bool align, bool required)
    {
        if (!align || bits.IsAligned)
        {
            return bits.TryReadEndOfLine();
        }

        if (required)
        {
            // T.4 fill can put the end of the marker, rather than its beginning, at the row boundary.
            var probe = bits;
            if (probe.TryReadEndOfLine() && probe.IsAligned)
            {
                bits = probe;
                return true;
            }
        }

        // Nonzero bits before the boundary may be a short row, not padding before another RTC code.
        return bits.TryAlignWithZeroFill() && bits.TryReadEndOfLine();
    }

    /// <summary>Checks the remaining RTC or EOFB codes without consuming an ordinary line's mode tag or data.</summary>
    /// <param name="bits">The position after the first EOL code.</param>
    /// <param name="options">The coding type and alignment controls.</param>
    /// <returns>Whether a complete terminating sequence was present.</returns>
    private static bool TryFinishBlock(scoped ref FaxBits bits, in CcittPdfFaxOptions options)
    {
        var probe = bits;
        var markers = options.EncodingScheme < 0 ? Group4EndCodes : Group3EndCodes;
        var align = options.EncodingScheme >= 0 && options.EncodedByteAlign && options.EndOfLine;
        var mixed = options.EncodingScheme > 0;
        for (var index = 0; index < markers; index++)
        {
            if (index != 0 && !ReadSignal(ref probe, align, required: true))
            {
                return false;
            }

            if (!mixed)
            {
                continue;
            }

            if (probe.Peek(1) == 0)
            {
                return false;
            }

            probe.Skip(1);
        }

        probe.Align();
        bits = probe;
        return true;
    }

    /// <summary>The total remaining budget and whether the preceding row needed resynchronization.</summary>
    /// <param name="Remaining">The number of additional rows that can be replaced.</param>
    /// <param name="PreviousDamaged">Whether the prior row was replaced and the next delimiter already consumed.</param>
    private readonly record struct Recovery(int Remaining, bool PreviousDamaged);
}
