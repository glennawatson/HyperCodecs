// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images;

/// <summary>Writes T.4 and T.6 codewords with PDF scan-line framing (ISO 32000-2 §7.4.6).</summary>
internal static class CcittPdfFaxEncoder
{
    /// <summary>A one-bit zero prefixed by the writer's length marker.</summary>
    private const ushort TwoDimensionalTag = 0b10;

    /// <summary>A one-bit one prefixed by the writer's length marker.</summary>
    private const ushort OneDimensionalTag = 0b11;

    /// <summary>The two EOL codes in the T.6 end-of-facsimile-block marker.</summary>
    private const int Group4EndCodes = 2;

    /// <summary>The six EOL codes in the T.4 return-to-control marker.</summary>
    private const int Group3EndCodes = 6;

    /// <summary>Writes packed rows without expanding them or changing the source polarity.</summary>
    /// <typeparam name="TWriter">The coded payload writer.</typeparam>
    /// <param name="pixels">The complete byte-aligned raster.</param>
    /// <param name="options">The PDF image dimensions and fax parameters.</param>
    /// <param name="destination">The coded output.</param>
    /// <param name="cancellationToken">Cancels coding and buffer writes.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    internal static void Encode<TWriter>(scoped ReadOnlySpan<byte> pixels, in CcittPdfFaxOptions options, ref TWriter destination, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var writer = destination ?? throw new ArgumentNullException(nameof(destination));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, options.PackedByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        var output = new FaxBitOutput<TWriter>(writer, false, cancellationToken);
        try
        {
            WriteRows(pixels, options, ref output, cancellationToken);
        }
        finally
        {
            // A reservation may have replaced the caller's rented buffer before the write failed.
            destination = output.Destination;
        }
    }

    /// <summary>Writes all PDF fax rows, the optional end marker and final padding.</summary>
    /// <typeparam name="TWriter">The coded payload writer.</typeparam>
    /// <param name="pixels">The complete byte-aligned raster.</param>
    /// <param name="options">The row coding and framing controls.</param>
    /// <param name="output">The coded output.</param>
    /// <param name="cancellationToken">Cancels coding and buffer writes.</param>
    private static void WriteRows<TWriter>(scoped ReadOnlySpan<byte> pixels, in CcittPdfFaxOptions options, scoped ref FaxBitOutput<TWriter> output, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var stride = options.Layout.RowBytes;
        for (var row = 0; row < options.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = row * stride;
            var scanLine = pixels.Slice(offset, stride);
            var twoDimensional = options.EncodingScheme < 0 || (options.EncodingScheme > 0 && row % options.EncodingScheme != 0);
            WriteLineSignal(ref output, options.EndOfLine, options.EncodedByteAlign);
            if (options.EncodingScheme > 0)
            {
                output.Write(twoDimensional ? TwoDimensionalTag : OneDimensionalTag);
            }

            if (twoDimensional)
            {
                var reference = offset == 0 ? ReadOnlySpan<byte>.Empty : pixels.Slice(offset - stride, stride);
                CcittGroup4Encoder.EncodeRow(ref output, scanLine, reference, options.Size.Width, options.BlackIsOne, cancellationToken);
            }
            else
            {
                CcittGroup3Encoder.WriteRow(ref output, scanLine, options.Size.Width, options.BlackIsOne, cancellationToken);
            }
        }

        if (options.EndOfBlock)
        {
            WriteBlockEnd(ref output, options);
        }

        output.Finish();
    }

    /// <summary>Writes optional fill and EOL before a row's mode tag or sample codes.</summary>
    /// <typeparam name="TWriter">The coded payload writer.</typeparam>
    /// <param name="output">The fax writer after the previous row.</param>
    /// <param name="endOfLine">Whether a line synchronization code is present.</param>
    /// <param name="align">Whether the sample codes or mixed-mode tag start at a byte boundary.</param>
    private static void WriteLineSignal<TWriter>(scoped ref FaxBitOutput<TWriter> output, bool endOfLine, bool align)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        if (align)
        {
            output.AlignAfter(endOfLine ? FaxBits.EndCodeWidth : 0);
        }

        if (endOfLine)
        {
            output.Write(FaxBitOutput<TWriter>.EndOfLine);
        }
    }

    /// <summary>Writes the termination pattern from T.4 §4.1.4 or §4.2.4, or T.6 §2.4.1.</summary>
    /// <typeparam name="TWriter">The coded payload writer.</typeparam>
    /// <param name="output">The writer after the last visible scan line.</param>
    /// <param name="options">The PDF framing controls.</param>
    private static void WriteBlockEnd<TWriter>(scoped ref FaxBitOutput<TWriter> output, in CcittPdfFaxOptions options)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var group4 = options.EncodingScheme < 0;
        var count = group4 ? Group4EndCodes : Group3EndCodes;
        var alignSignals = options.EncodedByteAlign && options.EndOfLine && !group4;
        if (options.EncodedByteAlign && !alignSignals)
        {
            output.AlignAfter(0);
        }

        for (var index = 0; index < count; index++)
        {
            WriteLineSignal(ref output, true, alignSignals);
            if (options.EncodingScheme > 0)
            {
                output.Write(OneDimensionalTag);
            }
        }
    }
}
