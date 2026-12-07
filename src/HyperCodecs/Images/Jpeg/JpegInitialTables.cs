// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Loads a JPEG tables-only datastream before decoding an abbreviated image.</summary>
internal static class JpegInitialTables
{
    /// <summary>Preloads the DHT and DQT definitions without concatenating the encoded streams.</summary>
    /// <param name="source">The tables-only stream, including SOI and EOI, or empty when absent.</param>
    /// <param name="huffman">The frame's empty Huffman tables.</param>
    /// <param name="quantisation">The frame's quantisation tables; empty for lossless frames.</param>
    /// <param name="precision">The precision of the frame's samples.</param>
    /// <param name="cancellationToken">Cancels table parsing.</param>
    /// <returns>The same Huffman tables with the global definitions loaded.</returns>
    /// <exception cref="InvalidDataException">The stream has invalid framing or a non-table marker.</exception>
    internal static JpegHuffmanTables Read(
        scoped ReadOnlySpan<byte> source,
        JpegHuffmanTables huffman,
        scoped Span<ushort> quantisation,
        int precision,
        CancellationToken cancellationToken)
    {
        quantisation.Clear();
        if (source.IsEmpty)
        {
            return huffman;
        }

        if (!JpegHeader.Matches(source))
        {
            throw new InvalidDataException("A JPEG tables stream must begin with SOI.");
        }

        source = source[sizeof(ushort)..];
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = JpegHeader.ReadMarker(ref source);
            if (marker == JpegMarker.EndOfImage && source.IsEmpty)
            {
                return huffman;
            }

            var segment = JpegHeader.ReadSegment(ref source);
            huffman = LoadMarker(huffman, quantisation, precision, marker, segment);
        }

        throw new InvalidDataException("A JPEG tables stream must end with EOI.");
    }

    /// <summary>Reads persistent tables and skips state that the next SOI would reset.</summary>
    /// <param name="huffman">The current Huffman definitions.</param>
    /// <param name="quantisation">The current quantisation storage.</param>
    /// <param name="precision">The sample precision of the destination frame.</param>
    /// <param name="marker">The type of the marker.</param>
    /// <param name="segment">The marker payload.</param>
    /// <returns>The Huffman definitions following this marker.</returns>
    /// <exception cref="InvalidDataException">The marker cannot occur in a tables-only datastream.</exception>
    private static JpegHuffmanTables LoadMarker(
        JpegHuffmanTables huffman,
        scoped Span<ushort> quantisation,
        int precision,
        JpegMarker marker,
        scoped ReadOnlySpan<byte> segment)
    {
        switch (marker)
        {
            case JpegMarker.DefineHuffmanTable:
            {
                return huffman.Define(segment, 0);
            }

            case JpegMarker.DefineQuantisationTable:
            {
                if (!quantisation.IsEmpty)
                {
                    JpegQuantisation.Define(segment, quantisation, precision, 0);
                }

                return huffman;
            }

            case JpegMarker.DefineArithmeticConditioning or JpegMarker.DefineRestartInterval or JpegMarker.Comment
                or (>= JpegMarker.Application0 and <= JpegMarker.Application15):
            {
                // TIFF Technical Note 2: DAC/DRI do not carry over; APP and COM are ignored.
                return huffman;
            }

            default:
            {
                throw new InvalidDataException("Unexpected JPEG marker in the tables-only datastream.");
            }
        }
    }
}
