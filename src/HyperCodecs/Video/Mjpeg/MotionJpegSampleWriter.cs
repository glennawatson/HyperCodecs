// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Mjpeg;

/// <summary>Assembles the field headers, segments and entropy bytes of a QuickTime Motion JPEG sample.</summary>
internal static class MotionJpegSampleWriter
{
    /// <summary>The full APP1 payload size and its JPEG marker and length.</summary>
    private const int Application1Bytes = 44;

    /// <summary>The size of the markerless header rounded up to sixteen bytes.</summary>
    private const int MarkerlessBytes = 48;

    /// <summary>The size of a field without the alignment bytes.</summary>
    private const int LengthWord = 2;

    /// <summary>The size of a field including its alignment bytes.</summary>
    private const int PaddedWord = 3;

    /// <summary>The offset to the second field or zero.</summary>
    private const int NextWord = 4;

    /// <summary>The index of the offset to the quantisation table.</summary>
    private const int QuantisationWord = 5;

    /// <summary>The index of the offset to the Huffman table.</summary>
    private const int HuffmanWord = 6;

    /// <summary>The index of the offset to the frame information.</summary>
    private const int FrameWord = 7;

    /// <summary>The index of the offset to the scan information.</summary>
    private const int ScanWord = 8;

    /// <summary>The index of the offset to the entropy data.</summary>
    private const int DataWord = 9;

    /// <summary>The mask for rounding up to the next sixteen-byte boundary.</summary>
    private const int AlignmentMask = 15;

    /// <summary>Validates both fields before emitting a complete sample to the destination.</summary>
    /// <param name="first">The first standalone JPEG.</param>
    /// <param name="second">The second JPEG, or empty for one picture.</param>
    /// <param name="markerless">Whether to produce Motion JPEG B rather than A.</param>
    /// <param name="destination">Receives the complete sample.</param>
    /// <param name="token">Cancels work without advancing the destination.</param>
    /// <exception cref="ArgumentException">The output overlaps a source or the field sizes are incompatible.</exception>
    internal static void Write(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, bool markerless, IBufferWriter<byte> destination, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var firstField = MotionJpegSourceFields.Read(first, markerless, token);
        var secondField = second.IsEmpty ? default : MotionJpegSourceFields.Read(second, markerless, token);
        if (!second.IsEmpty && (firstField.Size.Width != secondField.Size.Width || Math.Abs(firstField.Size.Height - secondField.Size.Height) > 1
            || firstField.Size.Height + secondField.Size.Height > ushort.MaxValue))
        {
            throw new ArgumentException("The JPEG fields must share a width and have matching or adjacent row counts.", nameof(second));
        }

        var firstLength = Length(first, firstField, markerless);
        var secondLength = second.IsEmpty ? 0 : Length(second, secondField, markerless);
        var split = Align(firstLength);
        var sampleLength = checked(split + Align(secondLength));
        var target = destination.GetSpan(sampleLength)[..sampleLength];
        if (target.Overlaps(first) || target.Overlaps(second))
        {
            throw new ArgumentException("The Motion JPEG sample must not overwrite its JPEG input.", nameof(destination));
        }

        WriteField(first, firstField, target[..split], firstLength, markerless, secondLength != 0, token);
        if (secondLength != 0)
        {
            WriteField(second, secondField, target[split..], secondLength, markerless, false, token);
        }

        destination.Advance(target.Length);
    }

    /// <summary>Measures the encoded field without padding.</summary>
    /// <param name="source">The original JPEG.</param>
    /// <param name="field">The measured marker and scan lengths.</param>
    /// <param name="markerless">Whether JPEG markers and stuffing are omitted.</param>
    /// <returns>The required output length.</returns>
    private static int Length(ReadOnlySpan<byte> source, in MotionJpegSourceField field, bool markerless) => markerless
        ? checked(MarkerlessBytes + (sizeof(ushort) + field.QuantisationBytes) + (sizeof(ushort) + field.HuffmanBytes)
            + source[field.Frame].Length + source[field.Scan].Length + source[field.Entropy].Length - field.StuffingBytes)
        : checked(source.Length + Application1Bytes);

    /// <summary>Rounds a field length up to a sixteen-byte boundary.</summary>
    /// <param name="length">The unpadded field size.</param>
    /// <returns>The padded size.</returns>
    private static int Align(int length) => checked(length + AlignmentMask) & ~AlignmentMask;

    /// <summary>Writes one complete field and its padding into a reserved part of the sample.</summary>
    /// <param name="source">The original JPEG.</param>
    /// <param name="field">The validated segment offsets and lengths.</param>
    /// <param name="target">The complete destination for this field.</param>
    /// <param name="length">The encoded size without padding.</param>
    /// <param name="markerless">Whether JPEG markers and stuffing are omitted.</param>
    /// <param name="hasNext">Whether a field follows this field.</param>
    /// <param name="token">Cancels validation and writing.</param>
    private static void WriteField(ReadOnlySpan<byte> source, in MotionJpegSourceField field, Span<byte> target, int length, bool markerless, bool hasNext, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var padded = target.Length;
        target[length..].Clear();
        target = target[..length];
        var header = markerless ? target[..MarkerlessBytes] : target.Slice(sizeof(ushort) + sizeof(uint), Application1Bytes - sizeof(uint));
        header.Clear();
        "mjpg"u8.CopyTo(header[sizeof(uint)..]);
        WriteWord(header, LengthWord, length);
        WriteWord(header, PaddedWord, padded);
        WriteWord(header, NextWord, hasNext ? padded : 0);
        if (markerless)
        {
            WriteMarkerless(source, field, target, token);
        }
        else
        {
            WriteApplication1(source, field, target, header);
        }
    }

    /// <summary>Inserts the QuickTime APP1 wrapper after the original SOI marker.</summary>
    /// <param name="source">The original JPEG.</param>
    /// <param name="field">The segment offsets in the original JPEG.</param>
    /// <param name="target">The encoded field.</param>
    /// <param name="header">The location for QuickTime's APP1 header words.</param>
    private static void WriteApplication1(ReadOnlySpan<byte> source, in MotionJpegSourceField field, Span<byte> target, Span<byte> header)
    {
        const int OffsetToMarker = Application1Bytes - sizeof(ushort);
        ReadOnlySpan<byte> markers = [byte.MaxValue, (byte)JpegMarker.StartOfImage, byte.MaxValue, (byte)JpegMarker.Application1];
        markers.CopyTo(target);
        BinaryPrimitives.WriteUInt16BigEndian(target[markers.Length..], Application1Bytes - sizeof(ushort));
        WriteWord(header, QuantisationWord, field.QuantisationAt + OffsetToMarker);
        WriteWord(header, HuffmanWord, field.HuffmanAt + OffsetToMarker);
        WriteWord(header, FrameWord, field.Frame.Start.Value + OffsetToMarker);
        WriteWord(header, ScanWord, field.Scan.Start.Value + OffsetToMarker);
        WriteWord(header, DataWord, field.Entropy.Start.Value + Application1Bytes);
        source[sizeof(ushort)..].CopyTo(target[(Application1Bytes + sizeof(ushort))..]);
    }

    /// <summary>Writes markerless tables and headers followed by the unstuffed scan.</summary>
    /// <param name="source">The original JPEG.</param>
    /// <param name="field">The segment offsets in the original JPEG.</param>
    /// <param name="target">The encoded field.</param>
    /// <param name="token">Cancels writing.</param>
    private static void WriteMarkerless(ReadOnlySpan<byte> source, in MotionJpegSourceField field, Span<byte> target, CancellationToken token)
    {
        var quantisation = MarkerlessBytes;
        var huffman = quantisation + sizeof(ushort) + field.QuantisationBytes;
        var frame = huffman + sizeof(ushort) + field.HuffmanBytes;
        var scan = frame + source[field.Frame].Length;
        var data = scan + source[field.Scan].Length;
        WriteWord(target, QuantisationWord, quantisation);
        WriteWord(target, HuffmanWord, huffman);
        WriteWord(target, FrameWord, frame);
        WriteWord(target, ScanWord, scan);
        WriteWord(target, DataWord, data);
        WriteTables(source[..field.Scan.End.Value], target[quantisation..huffman], target[huffman..frame], token);
        source[field.Frame].CopyTo(target[frame..scan]);
        source[field.Scan].CopyTo(target[scan..data]);
        CopyEntropy(source[field.Entropy], target[data..], token);
    }

    /// <summary>Combines any number of JPEG DQT and DHT segments into one section of each kind.</summary>
    /// <param name="source">The validated JPEG headers through the scan header.</param>
    /// <param name="quantisation">The reserved quantisation table section.</param>
    /// <param name="huffman">The reserved Huffman table section.</param>
    /// <param name="token">Cancels table writing.</param>
    private static void WriteTables(ReadOnlySpan<byte> source, Span<byte> quantisation, Span<byte> huffman, CancellationToken token)
    {
        BinaryPrimitives.WriteUInt16BigEndian(quantisation, (ushort)quantisation.Length);
        BinaryPrimitives.WriteUInt16BigEndian(huffman, (ushort)huffman.Length);
        quantisation = quantisation[sizeof(ushort)..];
        huffman = huffman[sizeof(ushort)..];
        source = source[sizeof(ushort)..];
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var marker = JpegHeader.ReadMarker(ref source);
            var segment = JpegHeader.ReadSegment(ref source);
            if (marker == JpegMarker.DefineQuantisationTable)
            {
                segment.CopyTo(quantisation);
                quantisation = quantisation[segment.Length..];
            }
            else if (marker == JpegMarker.DefineHuffmanTable)
            {
                segment.CopyTo(huffman);
                huffman = huffman[segment.Length..];
            }
        }
    }

    /// <summary>Copies entropy runs while omitting the already validated stuffed zeroes.</summary>
    /// <param name="source">The original stuffed scan.</param>
    /// <param name="target">The shorter destination without stuffed zeroes.</param>
    /// <param name="token">Cancels scan copying.</param>
    private static void CopyEntropy(ReadOnlySpan<byte> source, Span<byte> target, CancellationToken token)
    {
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var prefix = source.IndexOf(byte.MaxValue);
            if (prefix < 0)
            {
                source.CopyTo(target);
                return;
            }

            var count = prefix + 1;
            source[..count].CopyTo(target);
            source = source[(count + 1)..];
            target = target[count..];
        }
    }

    /// <summary>Writes one big-endian header word.</summary>
    /// <param name="header">The QuickTime field header.</param>
    /// <param name="index">The zero-based word number.</param>
    /// <param name="value">The value of the word.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteWord(Span<byte> header, int index, int value) => BinaryPrimitives.WriteInt32BigEndian(header[(index * sizeof(uint))..], value);
}
