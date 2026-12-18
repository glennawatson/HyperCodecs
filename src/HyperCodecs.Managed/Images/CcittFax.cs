// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Reads CCITT T.4 and T.6 bilevel blocks and writes Group 3 and Group 4 blocks.</summary>
public static class CcittFax
{
    /// <summary>The end-of-block framing selected by an enclosing format.</summary>
    private enum EndMarker
    {
        /// <summary>The row count determines the end of the block.</summary>
        None = 0,

        /// <summary>The end marker is followed by validated zero padding.</summary>
        ZeroPad = 1,

        /// <summary>The end marker is followed by unused bits up to the next byte.</summary>
        SkipPad = 2,
    }

    /// <summary>Writes the declared scan lines as packed bits, with one for black and zero for white.</summary>
    /// <param name="source">The coded scan lines. A trailing RTC or EOFB marker is not required or read.</param>
    /// <param name="destination">The output, separate from the input, with the first pixel in each row at the most significant bit and zero padding at the end.</param>
    /// <param name="options">The block dimensions, compression and input bit order.</param>
    /// <param name="cancellationToken">Cancels scan-line decoding.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, compression, or destination length are invalid.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the input.</exception>
    /// <exception cref="InvalidDataException">The fax block is damaged or truncated.</exception>
    public static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, CcittFaxOptions options, CancellationToken cancellationToken) =>
        _ = DecodeBlock(source, destination, options, new(true, false, false, EndMarker.None), cancellationToken);

    /// <summary>Writes a Group 4 block in the most-significant-bit-first order defined by T.6.</summary>
    /// <param name="pixels">The packed input, one for black and zero for white, with each row starting at a byte boundary.</param>
    /// <param name="size">The block dimensions.</param>
    /// <param name="destination">The writer that receives the block and its end marker.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may already contain partial output.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions or packed input length are invalid.</exception>
    public static void EncodeGroup4(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var options = new CcittFaxOptions(size, CcittFaxCompression.Group4, LeastSignificantBitFirst: false);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, options.PackedByteCount, nameof(pixels));
        CcittGroup4Encoder.Encode(pixels, size, destination, cancellationToken);
    }

    /// <summary>Writes a T.4 one-dimensional Group 3 page in most-significant-bit-first order, including its return-to-control marker.</summary>
    /// <param name="pixels">The packed input, one for black and zero for white, with each row starting at a byte boundary.</param>
    /// <param name="size">The page dimensions; row padding bits are ignored.</param>
    /// <param name="destination">The writer to append the page to.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain an incomplete page.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions or packed input length are invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeGroup3(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        CcittGroup3Encoder.Encode(pixels, size, destination, cancellationToken);

    /// <summary>Writes a Group 3 or Group 4 block with PDF CCITTFaxDecode framing.</summary>
    /// <param name="pixels">The exact packed most significant bit-first raster with each row on a byte boundary.</param>
    /// <param name="options">The image dimensions, coding, polarity and framing used by the PDF image dictionary.</param>
    /// <param name="destination">The writer to receive the filter stream bytes.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may already contain partial output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodePdf(ReadOnlySpan<byte> pixels, in CcittPdfFaxOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodePdf(pixels, options, ref destination, cancellationToken);

    /// <summary>Writes a PDF fax block directly to a writer that can hold stack-only state.</summary>
    /// <typeparam name="TWriter">The buffer writer type.</typeparam>
    /// <param name="pixels">The exact packed most significant bit-first raster with each row on a byte boundary.</param>
    /// <param name="options">The PDF image dimensions, coding, polarity and framing.</param>
    /// <param name="destination">The writer to append to. It retains changes made before a failure.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may already contain partial output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodePdf<TWriter>(scoped ReadOnlySpan<byte> pixels, in CcittPdfFaxOptions options, ref TWriter destination, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct =>
        CcittPdfFaxEncoder.Encode(pixels, options, ref destination, cancellationToken);

    /// <summary>Decodes a PDF CCITTFaxDecode stream into packed rows with the requested bit polarity.</summary>
    /// <param name="source">The encoded filter stream.</param>
    /// <param name="destination">The most significant bit-first samples, with each row on a byte boundary.</param>
    /// <param name="options">The PDF options, including the maximum visible height of the destination.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The number of complete rows written. The destination past those rows is untouched.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int DecodePdf(ReadOnlySpan<byte> source, Span<byte> destination, in CcittPdfFaxOptions options, CancellationToken cancellationToken) =>
        CcittPdfFaxDecoder.Decode(source, destination, options, CcittPdfFaxReadMode.Strict, cancellationToken);

    /// <summary>Decodes packed PDF fax rows with the selected marker and damaged-row handling.</summary>
    /// <param name="source">The encoded CCITTFaxDecode bytes.</param>
    /// <param name="destination">Receives the packed rows in the requested polarity.</param>
    /// <param name="options">The row capacity, coding and framing controls.</param>
    /// <param name="mode">The permitted recovery.</param>
    /// <param name="cancellationToken">Cancels row decoding and filling.</param>
    /// <returns>The number of decoded, substituted or partial rows, excluding trailing white fill.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int DecodePdf(ReadOnlySpan<byte> source, Span<byte> destination, in CcittPdfFaxOptions options, CcittPdfFaxReadMode mode, CancellationToken cancellationToken) =>
        CcittPdfFaxDecoder.Decode(source, destination, options, mode, cancellationToken);

    /// <summary>Decodes PDF fax rows when the image dimensions differ from the encoded row geometry.</summary>
    /// <param name="source">The encoded CCITTFaxDecode bytes.</param>
    /// <param name="destination">Receives the packed PDF samples in the requested polarity.</param>
    /// <param name="options">The encoded column count, available row count and framing.</param>
    /// <param name="rasterSize">The visible image dimensions. Missing samples are white and extra samples are clipped.</param>
    /// <param name="cancellationToken">Cancels row decoding and filling.</param>
    /// <returns>The number of decoded, substituted or partial rows, excluding trailing white fill.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int DecodePdfRaster(ReadOnlySpan<byte> source, Span<byte> destination, in CcittPdfFaxOptions options, ImageSize rasterSize, CancellationToken cancellationToken) =>
        CcittPdfFaxDecoder.DecodeRaster(source, destination, options, rasterSize, cancellationToken);

    /// <summary>Decodes TIFF 6.0 section 11 fax framing, including Group 4 white rows after an early EOFB.</summary>
    /// <param name="source">The encoded strip or tile.</param>
    /// <param name="destination">The packed sample buffer.</param>
    /// <param name="options">The block's dimensions, coding and fill order.</param>
    /// <param name="allowLiteral">Whether to interpret the uncompressed extension.</param>
    /// <param name="alignEndOfLine">Whether Group 3 line markers must end on a byte boundary.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void DecodeTiff(
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        CcittFaxOptions options,
        bool allowLiteral,
        bool alignEndOfLine,
        CancellationToken cancellationToken) =>
        _ = DecodeBlock(source, destination, options, new(allowLiteral, alignEndOfLine, options.Compression == CcittFaxCompression.Group4, EndMarker.None), cancellationToken);

    /// <summary>Decodes JBIG2 doubly modified read without the optional Group 4 extension codes.</summary>
    /// <param name="source">The coded block.</param>
    /// <param name="destination">The packed output, separate from the input.</param>
    /// <param name="size">The number of columns and rows to decode.</param>
    /// <param name="requireEndOfBlock">Whether to require an end-of-block marker and zero padding after the rows.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The bytes occupied by the required marker and its rows, or only the rows if no marker is required.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int DecodeModifiedModifiedRead(ReadOnlySpan<byte> source, Span<byte> destination, ImageSize size, bool requireEndOfBlock, CancellationToken cancellationToken) =>
        DecodeBlock(source, destination, new(size, CcittFaxCompression.Group4, false), new(false, false, false, requireEndOfBlock ? EndMarker.ZeroPad : EndMarker.None), cancellationToken);

    /// <summary>Decodes a T.88 §6.2.6 doubly modified read bitplane through its end marker and ignores unused bits up to the next byte.</summary>
    /// <param name="source">The coded block, which may be followed by another plane.</param>
    /// <param name="destination">The packed output, separate from the input.</param>
    /// <param name="size">The number of columns and rows to decode.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The byte offset immediately after the bitplane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int DecodeModifiedModifiedReadBitplane(ReadOnlySpan<byte> source, Span<byte> destination, ImageSize size, CancellationToken cancellationToken) =>
        DecodeBlock(source, destination, new(size, CcittFaxCompression.Group4, false), new(false, false, false, EndMarker.SkipPad), cancellationToken);

    /// <summary>Reads and validates the mode tag of a mixed T.4 scan line.</summary>
    /// <param name="bits">The reader at the one-bit tag.</param>
    /// <param name="firstRow">Whether the first row must use one-dimensional coding.</param>
    /// <returns>Whether the row uses two-dimensional coding.</returns>
    /// <exception cref="InvalidDataException">The first row is not one-dimensional.</exception>
    internal static bool ReadGroup3Tag(ref FaxBits bits, bool firstRow)
    {
        FaxReadErrors.ThrowIfError(TryReadGroup3Tag(ref bits, firstRow, out var twoDimensional));
        return twoDimensional;
    }

    /// <summary>Reads the mixed T.4 tag and checks the first line can be decoded independently.</summary>
    /// <param name="bits">The reader after the line marker.</param>
    /// <param name="firstRow">Whether this is the first raster row.</param>
    /// <param name="twoDimensional">Receives whether the line uses the reference raster.</param>
    /// <returns>The result of reading the line tag.</returns>
    internal static FaxReadError TryReadGroup3Tag(ref FaxBits bits, bool firstRow, out bool twoDimensional)
    {
        twoDimensional = bits.Peek(1) == 0;
        if (!bits.TrySkip(1))
        {
            return FaxReadError.EndOfInput;
        }

        return twoDimensional && firstRow ? FaxReadError.InvalidFirstMixedRow : FaxReadError.None;
    }

    /// <summary>Decodes the samples of a PDF row after its optional delimiter and mode tag.</summary>
    /// <param name="bits">The reader at the first sample code.</param>
    /// <param name="line">The current output row.</param>
    /// <param name="reference">The previous row's changing elements.</param>
    /// <param name="literal">The uncompressed state across sample codes.</param>
    /// <param name="twoDimensional">Whether to decode the row using a reference.</param>
    /// <param name="group4">Whether uncompressed samples may continue across rows.</param>
    /// <returns>The result of reading the row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FaxReadError TryDecodePdfRow(
        scoped ref FaxBits bits,
        scoped ref FaxScanLine line,
        scoped ref FaxReferenceLine reference,
        ref FaxLiteral? literal,
        bool twoDimensional,
        bool group4) =>
        TryDecodeRow(ref bits, ref line, ref reference, ref literal, new(twoDimensional, true, group4));

    /// <summary>Validates the image spans and decodes exactly the declared number of rows.</summary>
    /// <param name="source">The encoded block.</param>
    /// <param name="destination">The packed output, separate from the input.</param>
    /// <param name="options">The block dimensions, compression and input bit order.</param>
    /// <param name="framing">The enclosing format's line and block rules.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The number of input bytes consumed, including the last partial byte.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the input.</exception>
    private static int DecodeBlock(
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        CcittFaxOptions options,
        BlockFraming framing,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)options.Compression, (uint)CcittFaxCompression.Group4);
        var length = options.PackedByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        var output = destination[..length];
        if (source.Overlaps(output))
        {
            throw new ArgumentException("The destination overlaps the encoded fax block.", nameof(destination));
        }

        var bits = new FaxBits(source, options.LeastSignificantBitFirst, cancellationToken);
        return DecodeRows(bits, output, options, framing);
    }

    /// <summary>Decodes rows using the preceding output row as the reference line.</summary>
    /// <param name="bits">The reader at the beginning of the block.</param>
    /// <param name="destination">The packed output, limited to the declared rows.</param>
    /// <param name="options">The dimensions and line framing of the block.</param>
    /// <param name="framing">The enclosing format's line and block rules.</param>
    /// <returns>The number of input bytes consumed, including the last partial byte.</returns>
    private static int DecodeRows(scoped FaxBits bits, scoped Span<byte> destination, CcittFaxOptions options, BlockFraming framing)
    {
        var stride = options.RowBytes;
        var group4 = options.Compression == CcittFaxCompression.Group4;
        var modifiedHuffman = options.Compression == CcittFaxCompression.ModifiedHuffman;
        var literalEnabled = framing.AllowLiteral && !modifiedHuffman;
        FaxLiteral? literal = null;
        for (var offset = 0; offset < destination.Length; offset += stride)
        {
            bits.CancellationToken.ThrowIfCancellationRequested();
            if (framing.PadAfterEarlyMarker && TryReadTiffEndOfBlock(ref bits, literal))
            {
                destination[offset..].Clear();
                return bits.BytesConsumed;
            }

            var row = destination.Slice(offset, stride);
            var line = new FaxScanLine(row, options.Size.Width);
            var twoDimensional = ReadRowMode(ref bits, options.Compression, offset == 0, framing.AlignEndOfLine);
            ReadOnlySpan<byte> previous = twoDimensional && offset != 0 ? destination.Slice(offset - stride, stride) : [];
            var reference = new FaxReferenceLine(previous, options.Size.Width, bits.CancellationToken);
            FaxReadErrors.ThrowIfError(TryDecodeRow(ref bits, ref line, ref reference, ref literal, new(twoDimensional, literalEnabled, group4)));
            if (modifiedHuffman)
            {
                bits.Align();
            }
        }

        return FinishBlock(ref bits, literal, framing.Marker);
    }

    /// <summary>Looks for an early T.6 end marker, including a pending zero-sample literal exit.</summary>
    /// <param name="bits">The cursor at the next row boundary.</param>
    /// <param name="literal">Any pending uncompressed code.</param>
    /// <returns>Whether a complete marker was consumed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryReadTiffEndOfBlock(scoped ref FaxBits bits, FaxLiteral? literal)
    {
        if (literal is not { } pending)
        {
            return bits.TryReadEndOfBlockMarker();
        }

        // If another row follows, leave its literal exit and color tag for the normal decoder.
        var probe = bits;
        if (FaxLiteralCodes.TryFinishLiteral(ref probe, pending) != FaxReadError.None || !probe.TryReadEndOfBlockMarker())
        {
            return false;
        }

        bits = probe;
        return true;
    }

    /// <summary>Completes a pending uncompressed sequence and reads any required block terminator.</summary>
    /// <param name="bits">The reader immediately after the final declared row.</param>
    /// <param name="literal">The uncompressed mode state, if an exit code is still expected.</param>
    /// <param name="marker">The enclosing format's end-marker requirement.</param>
    /// <returns>The number of encoded bytes consumed.</returns>
    private static int FinishBlock(scoped ref FaxBits bits, FaxLiteral? literal, EndMarker marker)
    {
        if (literal is { } pending)
        {
            FaxReadErrors.ThrowIfError(FaxLiteralCodes.TryFinishLiteral(ref bits, pending));
        }

        return marker == EndMarker.None ? bits.BytesConsumed : bits.ReadEndOfBlock(marker == EndMarker.ZeroPad);
    }

    /// <summary>Consumes the line synchronization code and optional mode tag.</summary>
    /// <param name="bits">The reader at the beginning of the row.</param>
    /// <param name="compression">The enclosing block's compression.</param>
    /// <param name="firstRow">Whether the row begins an independently coded block.</param>
    /// <param name="alignEndOfLine">Whether the line marker must end on a byte boundary.</param>
    /// <returns>Whether the row uses two-dimensional coding.</returns>
    /// <exception cref="InvalidDataException">An aligned line marker ends between bytes.</exception>
    private static bool ReadRowMode(ref FaxBits bits, CcittFaxCompression compression, bool firstRow, bool alignEndOfLine)
    {
        if (compression is CcittFaxCompression.Group3OneDimensional or CcittFaxCompression.Group3Mixed)
        {
            bits.ReadEndOfLine();
            if (alignEndOfLine && !bits.IsAligned)
            {
                throw new InvalidDataException("The TIFF Group 3 end-of-line code is not byte-aligned.");
            }
        }

        return compression switch
        {
            CcittFaxCompression.Group4 => true,
            CcittFaxCompression.Group3Mixed => ReadGroup3Tag(ref bits, firstRow),
            _ => false,
        };
    }

    /// <summary>Decodes one complete scan line and preserves pending T.6 uncompressed samples.</summary>
    /// <param name="bits">The reader at the first sample code.</param>
    /// <param name="line">The current output row.</param>
    /// <param name="reference">The preceding row's changing elements.</param>
    /// <param name="literal">The uncompressed state across sample codes.</param>
    /// <param name="mode">The row coding and uncompressed extension rules.</param>
    /// <returns>The result of decoding a complete row.</returns>
    private static FaxReadError TryDecodeRow(scoped ref FaxBits bits, scoped ref FaxScanLine line, scoped ref FaxReferenceLine reference, ref FaxLiteral? literal, FaxRowMode mode)
    {
        while (line.Remaining > 0)
        {
            bits.CancellationToken.ThrowIfCancellationRequested();
            var error = literal switch
            {
                { } code => FaxLiteralCodes.TryWrite(ref bits, ref line, code, out literal),
                _ when mode.TwoDimensional => TryDecodeTwoDimensional(ref bits, ref line, ref reference, mode.AllowLiteral, out literal),
                _ => TryDecodeOneDimensional(ref bits, ref line, mode.AllowLiteral, out literal),
            };
            if (error != FaxReadError.None)
            {
                return error;
            }
        }

        if (mode.LiteralMayContinue || literal is not { } pending)
        {
            return FaxReadError.None;
        }

        literal = null;
        return FaxLiteralCodes.TryFinishLiteral(ref bits, pending);
    }

    /// <summary>Writes one run or enters uncompressed mode.</summary>
    /// <param name="bits">The reader at the run code.</param>
    /// <param name="line">The current output row.</param>
    /// <param name="allowLiteral">Whether the optional T.4 extension is available.</param>
    /// <param name="literal">Receives the uncompressed state when the run code is an escape.</param>
    /// <returns>The outcome of reading the run.</returns>
    private static FaxReadError TryDecodeOneDimensional(scoped ref FaxBits bits, scoped ref FaxScanLine line, bool allowLiteral, out FaxLiteral? literal)
    {
        literal = null;
        var error = FaxRunCodes.TryReadRun(ref bits, line.Black, line.Remaining, allowLiteral, out var run);
        if (error != FaxReadError.None)
        {
            return error;
        }

        if (run == FaxRunCodes.Literal)
        {
            literal = default(FaxLiteral);
            return FaxReadError.None;
        }

        line.WriteRun(run);
        return FaxReadError.None;
    }

    /// <summary>Applies one two-dimensional code to the current scan line.</summary>
    /// <param name="bits">The reader at the next mode code.</param>
    /// <param name="line">The current output row.</param>
    /// <param name="reference">The preceding row's changing elements.</param>
    /// <param name="allowLiteral">Whether the enclosing format permits uncompressed coding.</param>
    /// <param name="literal">Receives the uncompressed state when the mode code selects the extension.</param>
    /// <returns>The outcome of reading the mode and its parameters.</returns>
    private static FaxReadError TryDecodeTwoDimensional(
        scoped ref FaxBits bits,
        scoped ref FaxScanLine line,
        scoped ref FaxReferenceLine reference,
        bool allowLiteral,
        out FaxLiteral? literal)
    {
        literal = null;
        var error = FaxModeCodes.TryRead(ref bits, out var code);
        if (error != FaxReadError.None)
        {
            return error;
        }

        switch (code)
        {
            case FaxModeCodes.Horizontal:
                {
                    error = TryDecodeOneDimensional(ref bits, ref line, false, out literal);
                    return error == FaxReadError.None ? TryDecodeOneDimensional(ref bits, ref line, false, out literal) : error;
                }

            case FaxModeCodes.Literal:
                {
                    literal = default(FaxLiteral);
                    return allowLiteral ? FaxReadError.None : FaxReadError.LiteralForbidden;
                }

            case FaxModeCodes.Pass:
                {
                    // The second changing element lies right of the coding position and within the width, so the write cannot fail.
                    _ = line.TryWriteUntil(reference.GetChanges(line.ReferencePosition, line.Black).Second);
                    return FaxReadError.None;
                }

            default:
                {
                    var first = reference.GetFirstChange(line.ReferencePosition, line.Black);
                    var written = line.TryWriteUntil((long)first + code);
                    line.Black = !line.Black;
                    return written ? FaxReadError.None : FaxReadError.InvalidChange;
                }
        }
    }

    /// <summary>The coding rules for a particular scan line.</summary>
    /// <param name="TwoDimensional">Whether the line is coded relative to the reference line.</param>
    /// <param name="AllowLiteral">Whether an uncompressed code can appear on the line.</param>
    /// <param name="LiteralMayContinue">Whether uncompressed codes can span scan lines.</param>
    private readonly record struct FaxRowMode(bool TwoDimensional, bool AllowLiteral, bool LiteralMayContinue);

    /// <summary>The framing rules selected by the format enclosing a fax block.</summary>
    /// <param name="AllowLiteral">Whether uncompressed codes are allowed.</param>
    /// <param name="AlignEndOfLine">Whether a Group 3 line marker must end on a byte boundary.</param>
    /// <param name="PadAfterEarlyMarker">Whether a Group 4 end marker may replace the remaining white rows.</param>
    /// <param name="Marker">The required marker and padding after the last row.</param>
    private readonly record struct BlockFraming(bool AllowLiteral, bool AlignEndOfLine, bool PadAfterEarlyMarker, EndMarker Marker);
}
