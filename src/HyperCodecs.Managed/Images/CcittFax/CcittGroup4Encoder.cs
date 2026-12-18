// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Writes bilevel scan lines with the basic two-dimensional procedure in Recommendation T.6 section 2.2.</summary>
internal static class CcittGroup4Encoder
{
    /// <summary>Appends a Group 4 block, its end-of-facsimile-block code, and any zero padding needed for byte alignment.</summary>
    /// <param name="pixels">Packed most significant bit-first black bits, with each row starting on a byte boundary.</param>
    /// <param name="size">The number of columns and rows to encode; unused bits at the end of each row are ignored.</param>
    /// <param name="destination">The writer to append to.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain an incomplete block on cancellation.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions are invalid or the input does not contain all rows.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Encode(pixels, size, true, destination, cancellationToken);
    }

    /// <summary>Appends a Group 4 block without converting packed input polarity.</summary>
    /// <typeparam name="TWriter">The coded payload writer.</typeparam>
    /// <param name="pixels">Packed most significant bit-first samples with each row on a byte boundary.</param>
    /// <param name="size">The visible width and height.</param>
    /// <param name="blackIsOne">Whether a set bit represents black.</param>
    /// <param name="destination">The writer to append to.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode<TWriter>(ReadOnlySpan<byte> pixels, ImageSize size, bool blackIsOne, TWriter destination, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct =>
        _ = TryEncodeAtMost(pixels, size, blackIsOne, destination, long.MaxValue, cancellationToken);

    /// <summary>Encodes Group 4 until the finished output would be longer than the supplied limit.</summary>
    /// <typeparam name="TWriter">The temporary payload writer.</typeparam>
    /// <param name="pixels">The packed input samples.</param>
    /// <param name="size">The visible width and height.</param>
    /// <param name="blackIsOne">Whether a set sample represents black.</param>
    /// <param name="destination">The temporary destination, which may contain an incomplete block on failure.</param>
    /// <param name="maximumBytes">The inclusive length limit of this block.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>True if a complete block was written within the limit.</returns>
    internal static bool TryEncodeAtMost<TWriter>(ReadOnlySpan<byte> pixels, ImageSize size, bool blackIsOne, TWriter destination, long maximumBytes, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        cancellationToken.ThrowIfCancellationRequested();
        const int EndMarkerBytes = 3;
        if (maximumBytes < EndMarkerBytes)
        {
            return false;
        }

        var options = new CcittFaxOptions(size, CcittFaxCompression.Group4, false);
        var length = options.PackedByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels.Length, length);
        var stride = options.RowBytes;
        var output = new FaxBitOutput<TWriter>(destination, leastSignificantBitFirst: false, cancellationToken);
        for (var offset = 0; offset < length; offset += stride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.Slice(offset, stride);
            var reference = offset == 0 ? ReadOnlySpan<byte>.Empty : pixels.Slice(offset - stride, stride);
            EncodeRow(ref output, row, reference, size.Width, blackIsOne, cancellationToken);
            if (output.CompleteBytes > maximumBytes - EndMarkerBytes)
            {
                return false;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        // T.6 sections 2.4.1.1 and 2.4.1.2: two line codes form the end marker.
        output.Write(FaxBitOutput<TWriter>.EndOfLine);
        output.Write(FaxBitOutput<TWriter>.EndOfLine);
        output.Finish();
        return output.CompleteBytes <= maximumBytes;
    }

    /// <summary>Encodes one row against the packed reference line, without storing a table of changing elements.</summary>
    /// <typeparam name="TWriter">The coded payload writer.</typeparam>
    /// <param name="output">The bit writer at the start of the coding line.</param>
    /// <param name="row">The packed coding line.</param>
    /// <param name="referenceRow">The previous scan line, or empty for the imaginary white reference line.</param>
    /// <param name="width">The number of pixels in a line.</param>
    /// <param name="blackIsOne">Whether a set bit represents black.</param>
    /// <param name="cancellationToken">Cancels coding and run searches.</param>
    internal static void EncodeRow<TWriter>(
        scoped ref FaxBitOutput<TWriter> output,
        scoped ReadOnlySpan<byte> row,
        scoped ReadOnlySpan<byte> referenceRow,
        int width,
        bool blackIsOne,
        CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var reference = new FaxReferenceLine(referenceRow, width, blackIsOne, cancellationToken);
        var position = -1;
        var black = false;
        var next = FaxSampleChanges.Find(row, width, 0, !blackIsOne, cancellationToken);
        while (position < width)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // T.6 §§2.2.2–2.2.4: position and next are a0 and a1; test pass before vertical or horizontal.
            var (firstReference, secondReference) = reference.GetChanges(position, black);
            if (secondReference < next)
            {
                output.Write(FaxModeCodes.PassCode);
                position = secondReference;
                continue;
            }

            var offset = next - firstReference;
            if (Math.Abs(offset) <= FaxModeCodes.MaximumVerticalOffset)
            {
                output.Write(FaxModeCodes.GetVerticalCode(offset));
                position = next;
                black = !black;
            }
            else
            {
                var second = FaxSampleChanges.Find(row, width, next, black != blackIsOne, cancellationToken);
                output.Write(FaxModeCodes.HorizontalCode);

                // T.6 §2.2.5.1: the imaginary white pixel before the first column does not count in the run.
                FaxRunCodes.WriteRun(ref output, next - Math.Max(position, 0), black, cancellationToken);
                FaxRunCodes.WriteRun(ref output, second - next, !black, cancellationToken);
                position = second;
            }

            next = FaxSampleChanges.Find(row, width, position, black == blackIsOne, cancellationToken);
        }
    }
}
