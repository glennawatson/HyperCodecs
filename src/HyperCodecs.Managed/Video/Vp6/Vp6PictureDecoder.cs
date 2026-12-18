// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Vp6;

/// <summary>Decodes one VP6 picture of one stream into the stream's planes, in coded orientation.</summary>
internal static class Vp6PictureDecoder
{
    /// <summary>The bits of the field macroblock probability.</summary>
    private const int FieldProbabilityBits = 8;

    /// <summary>The probability scale.</summary>
    private const int ProbabilityScale = 256;

    /// <summary>Decodes a picture and makes it the previous picture.</summary>
    /// <param name="data">The picture.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="cancellationToken">Stops decoding between macroblock rows.</param>
    /// <returns>The decoded picture, which is now the stream's previous picture.</returns>
    /// <exception cref="InvalidDataException">The picture is not valid.</exception>
    internal static Vp6Planes Decode(ReadOnlySpan<byte> data, Vp6Stream stream, CancellationToken cancellationToken)
    {
        var header = Vp6HeaderReader.Read(data, stream, out var modes);
        if (header.IsKey && (header.Columns != stream.Columns || header.Rows != stream.Rows))
        {
            stream.Resize(header.Columns, header.Rows);
        }

        var current = stream.Current ??= stream.RentPicture();
        if (header.IsKey)
        {
            Vp6ModelReader.Reset(stream);
            stream.Modes.AsSpan().Fill((byte)Vp6Mode.Intra);
        }
        else
        {
            Vp6ModelReader.ReadModes(ref modes, stream.Model);
            Vp6ModelReader.ReadVectors(ref modes, stream.Model);
            stream.LastMode = Vp6Mode.InterNoVector;
        }

        Vp6ModelReader.ReadCoefficients(ref modes, stream, header.IsKey, header.UsesHuffmanModels);
        if (stream.IsInterlaced)
        {
            stream.FieldProbability = modes.ReadLiteral(FieldProbabilityBits);
        }

        Vp6AveragePrediction.StartPicture(stream);
        stream.IsFieldMacroblock = false;
        if (header.HasHuffmanPartition)
        {
            var huffman = new MostSignificantBitReader(data[header.SecondPartitionStart..]);
            DecodeMacroblocks(ref modes, ref modes, ref huffman, header, stream, current, cancellationToken);
        }
        else if (header.HasRangePartition)
        {
            var coefficients = new Vp6RangeDecoder(data[header.SecondPartitionStart..]);
            var unused = default(MostSignificantBitReader);
            DecodeMacroblocks(ref modes, ref coefficients, ref unused, header, stream, current, cancellationToken);
        }
        else
        {
            var unused = default(MostSignificantBitReader);
            DecodeMacroblocks(ref modes, ref modes, ref unused, header, stream, current, cancellationToken);
        }

        stream.Publish(current, header.IsKey || header.RefreshesGolden);
        return current;
    }

    /// <summary>Decodes every macroblock in raster order.</summary>
    /// <param name="modes">The range decoder for modes and vectors.</param>
    /// <param name="coefficients">The range decoder for coefficients, which may be the same decoder.</param>
    /// <param name="huffman">The Huffman coefficient partition, when used.</param>
    /// <param name="header">The picture's header, which says whether it is a key picture and whether coefficients are Huffman coded.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="current">The picture being decoded into.</param>
    /// <param name="cancellationToken">Stops decoding between macroblock rows.</param>
    private static void DecodeMacroblocks(
        ref Vp6RangeDecoder modes,
        ref Vp6RangeDecoder coefficients,
        ref MostSignificantBitReader huffman,
        Vp6FrameHeader header,
        Vp6Stream stream,
        Vp6Planes current,
        CancellationToken cancellationToken)
    {
        for (var row = 0; row < stream.Rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Vp6AveragePrediction.StartRow(stream);
            for (var column = 0; column < stream.Columns; column++)
            {
                if (stream.IsInterlaced)
                {
                    stream.IsFieldMacroblock = modes.Read(FieldProbability(stream, column));
                }

                var mode = header.IsKey ? Vp6Mode.Intra : Vp6VectorReader.Read(ref modes, stream, row, column);
                if (header.HasHuffmanPartition)
                {
                    Vp6HuffmanCoefficientReader.Read(ref huffman, stream);
                }
                else
                {
                    Vp6CoefficientReader.Read(ref coefficients, stream);
                }

                Vp6MacroblockRenderer.Render(stream, current, mode, row, column);
                Vp6AveragePrediction.NextMacroblock(stream);
            }
        }
    }

    /// <summary>Adapts the field macroblock probability to the previous macroblock in the row.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="column">The macroblock column.</param>
    /// <returns>The probability.</returns>
    private static int FieldProbability(Vp6Stream stream, int column)
    {
        var probability = stream.FieldProbability;
        if (column == 0)
        {
            return probability;
        }

        return stream.IsFieldMacroblock ? probability - (probability >> 1) : probability + ((ProbabilityScale - probability) >> 1);
    }
}
