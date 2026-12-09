// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Builds small JPEG marker streams for decoder error and recovery tests.</summary>
internal static class JpegTestStream
{
    /// <summary>The default sampling for a component that is not subsampled.</summary>
    internal const byte NoSampling = 0x11;

    /// <summary>The selector of the first detail Huffman table.</summary>
    internal const int DetailTable = 0x10;

    /// <summary>The lowest code length, in bits, that fits a table with one symbol.</summary>
    internal const int ShortestCode = 1;

    /// <summary>The first and only table identifier used by most tests.</summary>
    internal const int FirstTable = 0;

    /// <summary>The first scan component identifier.</summary>
    internal const int FirstComponent = 1;

    /// <summary>The second scan component identifier.</summary>
    internal const int SecondComponent = 2;

    /// <summary>The third scan component identifier.</summary>
    internal const int ThirdComponent = 3;

    /// <summary>The quantisation step used for every coefficient.</summary>
    internal const byte FlatStep = 1;

    /// <summary>The 8-bit sample depth.</summary>
    internal const int BytePrecision = 8;

    /// <summary>The 12-bit sample depth.</summary>
    internal const int ExtendedPrecision = 12;

    /// <summary>The number of bits in a byte, as a shift.</summary>
    private const int JpegEntropyBitsByte = JpegEntropyBits.ByteBits;

    /// <summary>Builds a start-of-image marker.</summary>
    /// <returns>The marker bytes.</returns>
    internal static byte[] Start() => [byte.MaxValue, (byte)JpegMarker.StartOfImage];

    /// <summary>Builds an end-of-image marker.</summary>
    /// <returns>The marker bytes.</returns>
    internal static byte[] End() => [byte.MaxValue, (byte)JpegMarker.EndOfImage];

    /// <summary>Builds a restart marker.</summary>
    /// <param name="index">The restart index from zero to seven.</param>
    /// <returns>The marker bytes.</returns>
    internal static byte[] Restart(int index) => [byte.MaxValue, (byte)(JpegMarker.DefineRestart0 + index)];

    /// <summary>Concatenates marker pieces in order.</summary>
    /// <param name="parts">The pieces.</param>
    /// <returns>The joined bytes.</returns>
    internal static byte[] Join(params byte[][] parts)
    {
        var length = 0;
        foreach (var part in parts)
        {
            length += part.Length;
        }

        var result = new byte[length];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }

        return result;
    }

    /// <summary>Builds a length-prefixed marker segment.</summary>
    /// <param name="marker">The marker.</param>
    /// <param name="payload">The payload after the length field.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] Segment(JpegMarker marker, params byte[] payload)
    {
        var result = new byte[sizeof(ushort) + sizeof(ushort) + payload.Length];
        result[0] = byte.MaxValue;
        result[1] = (byte)marker;
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(sizeof(ushort)), (ushort)(payload.Length + sizeof(ushort)));
        payload.CopyTo(result, sizeof(uint));
        return result;
    }

    /// <summary>Builds a restart interval segment.</summary>
    /// <param name="interval">The restart interval in coded units.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] RestartInterval(int interval) =>
        Segment(JpegMarker.DefineRestartInterval, (byte)(interval >> JpegEntropyBitsByte), (byte)interval);

    /// <summary>Builds an 8-bit quantisation table with every entry equal.</summary>
    /// <param name="table">The destination table.</param>
    /// <param name="step">The step for every entry.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] Quantisation(int table, byte step)
    {
        var payload = new byte[1 + JpegDiscreteCosineTransformOrder.Coefficients];
        payload[0] = (byte)table;
        payload.AsSpan(1).Fill(step);
        return Segment(JpegMarker.DefineQuantisationTable, payload);
    }

    /// <summary>Describes one frame component.</summary>
    /// <param name="identifier">The component identifier.</param>
    /// <param name="sampling">The packed sampling factors.</param>
    /// <param name="table">The quantisation table selector.</param>
    /// <returns>The component descriptor bytes.</returns>
    internal static byte[] Component(int identifier, byte sampling, int table) => [(byte)identifier, sampling, (byte)table];

    /// <summary>Builds a frame header.</summary>
    /// <param name="process">The start-of-frame marker.</param>
    /// <param name="precision">The sample precision.</param>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="components">The component descriptors.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] Frame(JpegMarker process, int precision, int width, int height, params byte[][] components)
    {
        var header = new byte[1 + sizeof(ushort) + sizeof(ushort) + 1];
        header[0] = (byte)precision;
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(1), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(1 + sizeof(ushort)), (ushort)width);
        header[^1] = (byte)components.Length;
        return Segment(process, Join([header, .. components]));
    }

    /// <summary>Builds a gray frame header.</summary>
    /// <param name="process">The start-of-frame marker.</param>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] GrayFrame(JpegMarker process, int width, int height) =>
        Frame(process, BytePrecision, width, height, Component(FirstComponent, NoSampling, FirstTable));

    /// <summary>Builds a three-component frame header with identical sampling.</summary>
    /// <param name="process">The start-of-frame marker.</param>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="sampling">The packed sampling factors of every component.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] ColorFrame(JpegMarker process, int width, int height, byte sampling) =>
        Frame(
            process,
            BytePrecision,
            width,
            height,
            Component(FirstComponent, sampling, FirstTable),
            Component(SecondComponent, sampling, FirstTable),
            Component(ThirdComponent, sampling, FirstTable));

    /// <summary>Builds a Huffman table whose symbols all have the same code length.</summary>
    /// <param name="classAndTable">The table class in the high nibble and identifier in the low nibble.</param>
    /// <param name="codeLength">The shared code length in bits.</param>
    /// <param name="symbols">The symbols in code order.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] Huffman(int classAndTable, int codeLength, params byte[] symbols)
    {
        var counts = new byte[JpegHuffman.CodeLengths];
        counts[codeLength - 1] = (byte)symbols.Length;
        return Segment(JpegMarker.DefineHuffmanTable, Join([(byte)classAndTable], counts, symbols));
    }

    /// <summary>Builds a Huffman table from explicit code length counts.</summary>
    /// <param name="classAndTable">The table class in the high nibble and identifier in the low nibble.</param>
    /// <param name="counts">The number of codes at each length.</param>
    /// <param name="symbols">The symbols in code order.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] HuffmanCounts(int classAndTable, byte[] counts, params byte[] symbols) =>
        Segment(JpegMarker.DefineHuffmanTable, Join([(byte)classAndTable], counts, symbols));

    /// <summary>Describes one scan component.</summary>
    /// <param name="identifier">The component identifier.</param>
    /// <param name="tables">The average table in the high nibble and detail table in the low nibble.</param>
    /// <returns>The selector bytes.</returns>
    internal static byte[] Selector(int identifier, int tables) => [(byte)identifier, (byte)tables];

    /// <summary>Builds a scan header.</summary>
    /// <param name="start">The first coefficient.</param>
    /// <param name="end">The last coefficient.</param>
    /// <param name="approximation">The packed successive approximation.</param>
    /// <param name="selectors">The scan component selectors.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] Scan(int start, int end, int approximation, params byte[][] selectors) =>
        Segment(JpegMarker.StartOfScan, Join([[(byte)selectors.Length], .. selectors, [(byte)start, (byte)end, (byte)approximation]]));

    /// <summary>Builds a sequential scan header covering all detail coefficients.</summary>
    /// <param name="selectors">The scan component selectors.</param>
    /// <returns>The segment bytes.</returns>
    internal static byte[] SequentialScan(params byte[][] selectors) =>
        Scan(0, JpegDiscreteCosineTransformOrder.Coefficients - 1, 0, selectors);

    /// <summary>Builds a minimal gray baseline stream whose blocks are all empty.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="entropy">The entropy bytes of the scan.</param>
    /// <returns>The JPEG bytes.</returns>
    internal static byte[] BaselineGray(int width, int height, byte[] entropy) => Join(
        Start(),
        Quantisation(FirstTable, FlatStep),
        GrayFrame(JpegMarker.StartOfFrame0, width, height),
        Huffman(FirstTable, ShortestCode, 0),
        Huffman(DetailTable, ShortestCode, 0),
        SequentialScan(Selector(FirstComponent, FirstTable)),
        entropy,
        End());

    /// <summary>Packs a string of bit characters into stuffed entropy bytes, padded with one bits.</summary>
    /// <param name="bits">Zeros and ones in transmission order; other characters are ignored.</param>
    /// <returns>The entropy bytes.</returns>
    internal static byte[] Entropy(string bits)
    {
        var result = new List<byte>();
        var current = 0;
        var count = 0;
        foreach (var character in bits)
        {
            if (character is not ('0' or '1'))
            {
                continue;
            }

            current = (current << 1) | (character - '0');
            count++;
            if (count != JpegEntropyBits.ByteBits)
            {
                continue;
            }

            Add(result, current);
            current = 0;
            count = 0;
        }

        var padding = (JpegEntropyBits.ByteBits - count) % JpegEntropyBits.ByteBits;
        if (padding == 0)
        {
            return [.. result];
        }

        Add(result, (current << padding) | ((1 << padding) - 1));
        return [.. result];
    }

    /// <summary>Appends an entropy byte, inserting the stuffing zero after FF.</summary>
    /// <param name="target">The output.</param>
    /// <param name="value">The byte.</param>
    private static void Add(List<byte> target, int value)
    {
        target.Add((byte)value);
        if (value != byte.MaxValue)
        {
            return;
        }

        target.Add(0);
    }
}
