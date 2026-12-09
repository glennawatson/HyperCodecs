// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes the T.81 Annex B image markers and the JFIF or Adobe application header.</summary>
internal static class JpegEncoderMarkers
{
    /// <summary>The number of frame payload bytes before its component descriptors.</summary>
    private const int FramePrefix = 1 + sizeof(ushort) + sizeof(ushort) + 1;

    /// <summary>The frame-payload position of the image width.</summary>
    private const int WidthOffset = 1 + sizeof(ushort);

    /// <summary>The number of bytes in one SOS component descriptor.</summary>
    private const int SelectorBytes = 2;

    /// <summary>The spectral endpoints and successive approximation byte at the end of SOS.</summary>
    private const int BandBytes = 3;

    /// <summary>The payload bytes of one eight-bit DQT table, including its selector.</summary>
    private const int QuantisationTableBytes = JpegDiscreteCosineTransformOrder.Coefficients + 1;

    /// <summary>Gets SOI followed by the no-thumbnail JFIF 1.02 APP0 segment with square pixels (T.871 §10.1).</summary>
    private static ReadOnlySpan<byte> JfifHeader =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10,
        0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x02, 0x00,
        0x00, 0x01, 0x00, 0x01, 0x00, 0x00,
    ];

    /// <summary>Writes the application, frame and tables before any scans (T.81 B.2).</summary>
    /// <param name="size">The positive dimensions that fit in an unsigned 16-bit field.</param>
    /// <param name="sampling">The component count and luminance sampling factors.</param>
    /// <param name="steps">The quantisation tables in coefficient order.</param>
    /// <param name="definitions">The custom Huffman definitions, or empty for the Annex K tables.</param>
    /// <param name="restartInterval">The number of coded units per restart interval, or zero.</param>
    /// <param name="frame">The sequential or progressive start-of-frame marker.</param>
    /// <param name="destination">The output positioned at the start of an image.</param>
    internal static void WriteHeader(
        ImageSize size,
        JpegEncoderSampling sampling,
        ReadOnlySpan<byte> steps,
        ReadOnlySpan<byte> definitions,
        ushort restartInterval,
        JpegMarker frame,
        IBufferWriter<byte> destination)
    {
        if (sampling.Components == JpegEncoderSampling.InkComponents)
        {
            WriteAdobe(sampling.Color, destination);
        }
        else
        {
            destination.Write(JfifHeader);
        }

        WriteQuantisation(destination, steps, sampling.TablePairs);
        WriteFrame(size, sampling, frame, destination);
        WriteHuffman(destination, definitions, sampling.TablePairs == 1);
        if (restartInterval != 0)
        {
            WriteRestartInterval(destination, restartInterval);
        }
    }

    /// <summary>Measures the abbreviated tables specification used by TIFF Technical Note 2.</summary>
    /// <param name="tablePairs">The number of referenced luminance and chrominance table pairs.</param>
    /// <returns>The complete SOI, DQT, DHT, and EOI length.</returns>
    internal static int SharedTablesLength(int tablePairs) =>
        sizeof(ushort) + sizeof(uint) + (tablePairs * QuantisationTableBytes)
        + sizeof(uint) + JpegEncoderTables.HuffmanPayloadLength(tablePairs == 1) + sizeof(ushort);

    /// <summary>Writes a tables-only JPEG datastream without frame, scan or restart markers.</summary>
    /// <param name="steps">The quantisation steps in coefficient order.</param>
    /// <param name="tablePairs">The number of table pairs in the frame.</param>
    /// <param name="destination">The TIFF JPEGTables field payload.</param>
    internal static void WriteSharedTables(ReadOnlySpan<byte> steps, int tablePairs, IBufferWriter<byte> destination)
    {
        var bytes = SharedTablesLength(tablePairs);
        WriteSharedTables(steps, tablePairs, destination.GetSpan(bytes)[..bytes]);
        destination.Advance(bytes);
    }

    /// <summary>Writes the tables-only datastream into a span of exactly the measured length.</summary>
    /// <param name="steps">The quantisation steps in coefficient order.</param>
    /// <param name="tablePairs">The number of table pairs in each frame.</param>
    /// <param name="destination">The complete TIFF JPEGTables field payload.</param>
    internal static void WriteSharedTables(ReadOnlySpan<byte> steps, int tablePairs, Span<byte> destination)
    {
        const int BoundaryBytes = sizeof(ushort);
        var quantisation = tablePairs * QuantisationTableBytes;
        var lumaOnly = tablePairs == 1;
        var huffman = JpegEncoderTables.HuffmanPayloadLength(lumaOnly);
        destination[0] = byte.MaxValue;
        destination[1] = (byte)JpegMarker.StartOfImage;
        var quantisationMarker = destination[BoundaryBytes..];
        SetSegmentPrefix(quantisationMarker, JpegMarker.DefineQuantisationTable, quantisation);
        SetQuantisation(quantisationMarker[sizeof(uint)..], steps, tablePairs);
        var huffmanMarker = quantisationMarker[(sizeof(uint) + quantisation)..];
        SetSegmentPrefix(huffmanMarker, JpegMarker.DefineHuffmanTable, huffman);
        SetDefaultHuffman(huffmanMarker[sizeof(uint)..], lumaOnly);
        destination[^BoundaryBytes] = byte.MaxValue;
        destination[^1] = (byte)JpegMarker.EndOfImage;
    }

    /// <summary>Starts a JPEG segment that uses the enclosing TIFF's global tables.</summary>
    /// <typeparam name="TWriter">The destination of the JPEG segment.</typeparam>
    /// <param name="size">The actual strip dimensions, without minimum coded unit padding.</param>
    /// <param name="sampling">The component count and sampling factors.</param>
    /// <param name="destination">The output at the start of a TIFF strip.</param>
    internal static void WriteAbbreviatedHeader<TWriter>(ImageSize size, JpegEncoderSampling sampling, TWriter destination)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        WriteStart(destination);
        WriteFrame(size, sampling, JpegMarker.StartOfFrame0, destination);
    }

    /// <summary>Writes the end-of-image marker without entropy byte stuffing.</summary>
    /// <typeparam name="TWriter">The destination of the JPEG segment.</typeparam>
    /// <param name="destination">The output after the final aligned entropy byte.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteEnd<TWriter>(TWriter destination)
        where TWriter : IBufferWriter<byte>, allows ref struct => WriteBoundary(destination, JpegMarker.EndOfImage);

    /// <summary>Writes a marker followed by its length, which includes the length field.</summary>
    /// <param name="destination">The marker destination.</param>
    /// <param name="marker">The segment marker.</param>
    /// <param name="payload">The number of bytes following the length field.</param>
    internal static void WriteSegmentPrefix(IBufferWriter<byte> destination, JpegMarker marker, int payload)
    {
        Span<byte> prefix = stackalloc byte[sizeof(uint)];
        SetSegmentPrefix(prefix, marker, payload);
        destination.Write(prefix);
    }

    /// <summary>Writes the spectral and successive approximation scan fields (T.81 B.2.3 and G.1.1.1).</summary>
    /// <typeparam name="TWriter">The destination of the JPEG segment.</typeparam>
    /// <param name="sampling">The frame's component layout.</param>
    /// <param name="band">The spectral coefficients in the scan.</param>
    /// <param name="firstComponent">The first component's frame index.</param>
    /// <param name="componentCount">The number of consecutive components in the scan.</param>
    /// <param name="destination">The output at the start of the scan.</param>
    internal static void WriteScan<TWriter>(JpegEncoderSampling sampling, JpegEncoderBand band, int firstComponent, int componentCount, TWriter destination)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var identifiers = ComponentIdentifiers(sampling);
        var payloadBytes = 1 + (componentCount * SelectorBytes) + BandBytes;
        var totalBytes = sizeof(uint) + payloadBytes;
        var output = destination.GetSpan(totalBytes);
        SetSegmentPrefix(output, JpegMarker.StartOfScan, payloadBytes);
        output[sizeof(uint)] = (byte)componentCount;
        var fields = output[(sizeof(uint) + 1)..];
        var endComponent = firstComponent + componentCount;
        for (var component = firstComponent; component < endComponent; component++)
        {
            var pair = sampling.TablePair(component);
            fields[0] = identifiers[component];
            fields[1] = band.Selectors(pair);
            fields = fields[SelectorBytes..];
        }

        fields[0] = band.First;
        fields[1] = band.Last;
        fields[BandBytes - 1] = band.Approximation.Packed;
        destination.Advance(totalBytes);
    }

    /// <summary>Writes the start marker without a standalone application header.</summary>
    /// <typeparam name="TWriter">The destination of the JPEG segment.</typeparam>
    /// <param name="destination">The output at a datastream boundary.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteStart<TWriter>(TWriter destination)
        where TWriter : IBufferWriter<byte>, allows ref struct => WriteBoundary(destination, JpegMarker.StartOfImage);

    /// <summary>Writes a datastream boundary marker without a length field.</summary>
    /// <typeparam name="TWriter">The destination of the JPEG segment.</typeparam>
    /// <param name="destination">The output at the boundary.</param>
    /// <param name="marker">The SOI or EOI marker.</param>
    private static void WriteBoundary<TWriter>(TWriter destination, JpegMarker marker)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var output = destination.GetSpan(sizeof(ushort));
        output[0] = byte.MaxValue;
        output[1] = (byte)marker;
        destination.Advance(sizeof(ushort));
    }

    /// <summary>Initializes the marker and length before a segment's data.</summary>
    /// <param name="prefix">The destination's first four bytes.</param>
    /// <param name="marker">The segment marker.</param>
    /// <param name="payload">The number of bytes following the length field.</param>
    private static void SetSegmentPrefix(Span<byte> prefix, JpegMarker marker, int payload)
    {
        prefix[0] = byte.MaxValue;
        prefix[1] = (byte)marker;
        BinaryPrimitives.WriteUInt16BigEndian(prefix[sizeof(ushort)..], (ushort)(payload + sizeof(ushort)));
    }

    /// <summary>Writes SOI and Adobe's APP14 color transform marker (Adobe TN 5116 §18).</summary>
    /// <param name="color">The CMYK or YCCK representation.</param>
    /// <param name="destination">The output at the start of an image.</param>
    private static void WriteAdobe(JpegColor color, IBufferWriter<byte> destination)
    {
        const byte LumaChromaBlackTransform = 2;
        const ushort Version = 101;
        const int IdentifierBytes = 5;
        const int PayloadBytes = IdentifierBytes + sizeof(ushort) + sizeof(uint) + 1;
        const int HeaderBytes = sizeof(ushort) + sizeof(uint) + PayloadBytes;
        var header = destination.GetSpan(HeaderBytes)[..HeaderBytes];
        header[0] = byte.MaxValue;
        header[1] = (byte)JpegMarker.StartOfImage;
        SetSegmentPrefix(header[sizeof(ushort)..], JpegMarker.Application14, PayloadBytes);
        var payload = header[^PayloadBytes..];
        "Adobe"u8.CopyTo(payload);
        BinaryPrimitives.WriteUInt16BigEndian(payload[IdentifierBytes..], Version);
        BinaryPrimitives.WriteUInt32BigEndian(payload[(IdentifierBytes + sizeof(ushort))..], 0);
        payload[^1] = color == JpegColor.LumaChromaBlack ? LumaChromaBlackTransform : (byte)0;
        destination.Advance(HeaderBytes);
    }

    /// <summary>Writes the frame dimensions and component descriptors (T.81 B.2.2).</summary>
    /// <typeparam name="TWriter">The destination of the JPEG segment.</typeparam>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="sampling">The luminance sampling factors.</param>
    /// <param name="marker">The frame's JPEG coding process.</param>
    /// <param name="destination">The output positioned at the frame header.</param>
    private static void WriteFrame<TWriter>(ImageSize size, JpegEncoderSampling sampling, JpegMarker marker, TWriter destination)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        const byte Precision = 8;
        var identifiers = ComponentIdentifiers(sampling);
        var payloadBytes = FramePrefix + (identifiers.Length * JpegHeader.ComponentBytes);
        var totalBytes = sizeof(uint) + payloadBytes;
        var output = destination.GetSpan(totalBytes);
        SetSegmentPrefix(output, marker, payloadBytes);
        var frame = output[sizeof(uint)..];
        frame[0] = Precision;
        BinaryPrimitives.WriteUInt16BigEndian(frame[1..], (ushort)size.Height);
        BinaryPrimitives.WriteUInt16BigEndian(frame[WidthOffset..], (ushort)size.Width);
        frame[FramePrefix - 1] = (byte)identifiers.Length;
        var fields = frame[FramePrefix..];
        for (var component = 0; component < identifiers.Length; component++)
        {
            var pair = sampling.TablePair(component);
            fields[0] = identifiers[component];
            fields[1] = pair == 0 ? sampling.LumaCode : JpegEncoderSampling.SingleBlock;
            fields[JpegHeader.ComponentBytes - 1] = (byte)pair;
            fields = fields[JpegHeader.ComponentBytes..];
        }

        destination.Advance(totalBytes);
    }

    /// <summary>Gets frame component identifiers for standard or Adobe CMYK color data.</summary>
    /// <param name="sampling">The color representation and component count.</param>
    /// <returns>The component identifiers in frame order.</returns>
    private static ReadOnlySpan<byte> ComponentIdentifiers(JpegEncoderSampling sampling)
    {
        ReadOnlySpan<byte> numeric = [1, 2, 3, 4];
        return sampling.Color == JpegColor.AdobeCyanMagentaYellowBlack ? "CMYK"u8 : numeric[..sampling.Components];
    }

    /// <summary>Writes the selected eight-bit inverse quantisation tables in zigzag order.</summary>
    /// <param name="destination">The marker destination.</param>
    /// <param name="steps">The tables in coefficient order.</param>
    /// <param name="tableCount">The number of tables to write.</param>
    private static void WriteQuantisation(IBufferWriter<byte> destination, ReadOnlySpan<byte> steps, int tableCount)
    {
        var payloadBytes = tableCount * QuantisationTableBytes;
        WriteSegmentPrefix(destination, JpegMarker.DefineQuantisationTable, payloadBytes);
        SetQuantisation(destination.GetSpan(payloadBytes), steps, tableCount);
        destination.Advance(payloadBytes);
    }

    /// <summary>Serializes quantisation steps in zigzag order.</summary>
    /// <param name="target">The payload after the DQT marker and length.</param>
    /// <param name="steps">The tables in coefficient order.</param>
    /// <param name="tableCount">The number of tables to write.</param>
    private static void SetQuantisation(Span<byte> target, ReadOnlySpan<byte> steps, int tableCount)
    {
        var order = JpegDiscreteCosineTransformOrder.Zigzag;
        for (var table = 0; table < tableCount; table++)
        {
            var offset = table * QuantisationTableBytes;
            var values = steps.Slice(table * JpegDiscreteCosineTransformOrder.Coefficients, JpegDiscreteCosineTransformOrder.Coefficients);
            target[offset] = (byte)table;
            for (var index = 0; index < order.Length; index++)
            {
                target[offset + index + 1] = values[order[index]];
            }
        }
    }

    /// <summary>Writes average and detail definitions in one marker segment.</summary>
    /// <param name="destination">The marker destination.</param>
    /// <param name="definitions">The custom definitions, or empty for the Annex K tables.</param>
    /// <param name="lumaOnly">Whether the chrominance tables are unused.</param>
    private static void WriteHuffman(IBufferWriter<byte> destination, ReadOnlySpan<byte> definitions, bool lumaOnly)
    {
        if (!definitions.IsEmpty)
        {
            WriteSegmentPrefix(destination, JpegMarker.DefineHuffmanTable, definitions.Length);
            destination.Write(definitions);
            return;
        }

        var bytes = JpegEncoderTables.HuffmanPayloadLength(lumaOnly);
        WriteSegmentPrefix(destination, JpegMarker.DefineHuffmanTable, bytes);
        SetDefaultHuffman(destination.GetSpan(bytes), lumaOnly);
        destination.Advance(bytes);
    }

    /// <summary>Copies the Annex K definitions into the DHT payload.</summary>
    /// <param name="target">The payload after the DHT marker and length.</param>
    /// <param name="lumaOnly">Whether chrominance tables are unused.</param>
    private static void SetDefaultHuffman(Span<byte> target, bool lumaOnly)
    {
        const int TableCount = JpegEncoderTables.TablePairs + JpegEncoderTables.TablePairs;
        var step = lumaOnly ? JpegEncoderTables.TablePairs : 1;
        for (var table = 0; table < TableCount; table += step)
        {
            var definition = JpegEncoderTables.HuffmanDefinition(table);
            definition.CopyTo(target);
            target = target[definition.Length..];
        }
    }

    /// <summary>Writes the restart interval definition (T.81 B.2.4.4).</summary>
    /// <param name="destination">The output before SOS.</param>
    /// <param name="interval">The number of coded units per interval.</param>
    private static void WriteRestartInterval(IBufferWriter<byte> destination, ushort interval)
    {
        const int SegmentBytes = sizeof(uint) + sizeof(ushort);
        var segment = destination.GetSpan(SegmentBytes);
        SetSegmentPrefix(segment, JpegMarker.DefineRestartInterval, sizeof(ushort));
        BinaryPrimitives.WriteUInt16BigEndian(segment[sizeof(uint)..], interval);
        destination.Advance(SegmentBytes);
    }
}
