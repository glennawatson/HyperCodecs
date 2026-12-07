// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Encodes the one-dimensional Group 3 run and line codes in Recommendation T.4 section 4.1.</summary>
internal static class CcittGroup3Encoder
{
    /// <summary>The number of consecutive end-of-line codes in the T.4 return-to-control marker.</summary>
    private const int ReturnToControlLines = 6;

    /// <summary>Writes a standalone Group 3 page including its return-to-control marker.</summary>
    /// <param name="pixels">Exactly the byte-aligned scan lines with the most significant bit first and one for black.</param>
    /// <param name="size">The number of columns and rows; low padding bits of the input are ignored.</param>
    /// <param name="destination">The writer to receive the Group 3 page.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain part of the page.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeCore(pixels, size, destination, tiffStrip: false, cancellationToken);

    /// <summary>Writes a TIFF-FX Profile S strip with FillOrder 2, T4Options 0 and no return-to-control marker.</summary>
    /// <param name="pixels">Exactly the packed scan lines with the most significant bit first and one for black.</param>
    /// <param name="size">The dimensions of the strip, not including padding pixels.</param>
    /// <param name="destination">The writer to receive the strip payload.</param>
    /// <param name="cancellationToken">Cancels strip writing. Some bytes may have been committed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodeTiffFax(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeCore(pixels, size, destination, tiffStrip: true, cancellationToken);

    /// <summary>Writes alternating white and black runs in T.4 section 4.1.1 order.</summary>
    /// <typeparam name="TWriter">The coded payload writer.</typeparam>
    /// <param name="output">The writer immediately after any line delimiter or tag.</param>
    /// <param name="row">The packed samples for one row.</param>
    /// <param name="width">The number of pixels excluding padding.</param>
    /// <param name="blackIsOne">Whether set input bits represent black.</param>
    /// <param name="cancellationToken">Cancels run searching and output.</param>
    internal static void WriteRow<TWriter>(
        scoped ref FaxBitOutput<TWriter> output,
        scoped ReadOnlySpan<byte> row,
        int width,
        bool blackIsOne,
        CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        // Every row starts with a white run, even when its length is zero.
        var black = false;
        var position = 0;
        while (position < width)
        {
            var next = FaxSampleChanges.Find(row, width, position, black == blackIsOne, cancellationToken);
            FaxRunCodes.WriteRun(ref output, next - position, black, cancellationToken);
            position = next;
            black = !black;
        }
    }

    /// <summary>Writes one-dimensional rows with the framing of a raw page or a TIFF-FX strip.</summary>
    /// <param name="pixels">The byte-aligned rows of black and white pixels.</param>
    /// <param name="size">The size of the image or current strip.</param>
    /// <param name="destination">The destination to append to.</param>
    /// <param name="tiffStrip">Whether the output uses TIFF-FX Profile S strip framing.</param>
    /// <param name="cancellationToken">Cancels row coding.</param>
    private static void EncodeCore(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, bool tiffStrip, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var options = new CcittFaxOptions(size, CcittFaxCompression.Group3OneDimensional, tiffStrip);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, options.PackedByteCount, nameof(pixels));
        var stride = options.RowBytes;
        var output = new FaxBitOutput<IBufferWriter<byte>>(destination, options.LeastSignificantBitFirst, cancellationToken);
        for (var offset = 0; offset < pixels.Length; offset += stride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.Write(FaxBitOutput<IBufferWriter<byte>>.EndOfLine);
            WriteRow(ref output, pixels.Slice(offset, stride), size.Width, true, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!tiffStrip)
        {
            WriteReturnToControl(ref output);
        }

        output.Finish();
    }

    /// <summary>Writes the six end-of-line codes in T.4 section 4.1.4, including the end of the final data line.</summary>
    /// <param name="output">The writer immediately after the last row's samples.</param>
    private static void WriteReturnToControl(scoped ref FaxBitOutput<IBufferWriter<byte>> output)
    {
        for (var line = 0; line < ReturnToControlLines; line++)
        {
            output.Write(FaxBitOutput<IBufferWriter<byte>>.EndOfLine);
        }
    }
}
