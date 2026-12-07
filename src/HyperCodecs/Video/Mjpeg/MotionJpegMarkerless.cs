// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Mjpeg;

/// <summary>Reads the offset-indexed JPEG segments in a QuickTime Motion JPEG B field.</summary>
internal static class MotionJpegMarkerless
{
    /// <summary>The header's ten words, rounded up to the next sixteen-byte boundary.</summary>
    private const int HeaderBytes = 48;

    /// <summary>The quantisation table offset word.</summary>
    private const int QuantisationAt = 20;

    /// <summary>The Huffman table offset word.</summary>
    private const int HuffmanAt = 24;

    /// <summary>The frame segment offset word.</summary>
    private const int FrameAt = 28;

    /// <summary>The scan segment offset word.</summary>
    private const int ScanAt = 32;

    /// <summary>The entropy data offset word.</summary>
    private const int EntropyAt = 36;

    /// <summary>Checks the header and bounds of a field within the sample.</summary>
    /// <param name="source">The sample bytes starting at the field.</param>
    /// <returns>The field size, padding and next offset.</returns>
    /// <exception cref="InvalidDataException">The field's type or extent is invalid.</exception>
    internal static MotionJpegFieldBounds ReadBounds(ReadOnlySpan<byte> source)
    {
        if (source.Length < HeaderBytes || !source[sizeof(uint)..].StartsWith("mjpg"u8))
        {
            throw new InvalidDataException("Invalid QuickTime Motion JPEG B field header.");
        }

        return MotionJpegFieldBounds.Read(source, source.Length, HeaderBytes);
    }

    /// <summary>Reads the local tables, frame header, scan header and entropy without copying the data.</summary>
    /// <param name="source">The bounded field without its trailing hardware padding.</param>
    /// <param name="header">Receives the validated header and component offset.</param>
    /// <param name="token">Cancels field parsing.</param>
    /// <returns>The local table payloads and the single sequential entropy scan.</returns>
    /// <exception cref="InvalidDataException">A required segment is missing or extends into the entropy data.</exception>
    internal static JpegMarkerlessScan Read(ReadOnlySpan<byte> source, out JpegHeader header, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var frameOffset = ReadOffset(source, FrameAt);
        var frame = ReadSegment(source, frameOffset, out var frameEnd);
        header = JpegHeader.ReadMarkerless(frame, frameOffset + sizeof(ushort));

        var scanOffset = ReadOffset(source, ScanAt);
        var scan = ReadSegment(source, scanOffset == 0 ? frameEnd : scanOffset, out var scanEnd);
        var entropy = ReadOffset(source, EntropyAt);
        entropy = entropy == 0 ? scanEnd : entropy;
        if (entropy < Math.Max(frameEnd, scanEnd) || entropy >= source.Length || scan.IsEmpty)
        {
            throw new InvalidDataException("Invalid QuickTime Motion JPEG B scan extent.");
        }

        var headers = source[..entropy];
        var quantisation = ReadTable(headers, QuantisationAt);
        var huffman = ReadTable(headers, HuffmanAt);
        return new(quantisation, huffman, scan, source[entropy..]);
    }

    /// <summary>Reads a checked offset, preserving zero as an omitted value.</summary>
    /// <param name="source">The full field bytes.</param>
    /// <param name="position">The position of the offset word in the header.</param>
    /// <returns>A position within the field, or zero.</returns>
    /// <exception cref="InvalidDataException">The offset points outside the field data.</exception>
    private static int ReadOffset(ReadOnlySpan<byte> source, int position)
    {
        var offset = BinaryPrimitives.ReadUInt32BigEndian(source[position..]);
        if (offset != 0 && (offset < HeaderBytes || offset >= source.Length))
        {
            throw new InvalidDataException("QuickTime Motion JPEG B segment offset exceeds its field.");
        }

        return (int)offset;
    }

    /// <summary>Reads a table if the packet supplies one instead of relying on the track default.</summary>
    /// <param name="source">The field before the entropy data.</param>
    /// <param name="position">The table offset's header position.</param>
    /// <returns>The table payload, or an empty span when omitted.</returns>
    private static ReadOnlySpan<byte> ReadTable(ReadOnlySpan<byte> source, int position)
    {
        var offset = ReadOffset(source, position);
        return offset == 0 ? [] : ReadSegment(source, offset, out _);
    }

    /// <summary>Uses the segment's JPEG length word without expecting its marker bytes.</summary>
    /// <param name="source">The bytes containing the segment.</param>
    /// <param name="offset">The segment's position in the field.</param>
    /// <param name="end">Receives the position immediately following the segment.</param>
    /// <returns>The payload excluding its length word.</returns>
    /// <exception cref="InvalidDataException">The segment is missing or its length exceeds the field.</exception>
    private static ReadOnlySpan<byte> ReadSegment(ReadOnlySpan<byte> source, int offset, out int end)
    {
        if (offset == 0)
        {
            throw new InvalidDataException("Missing required QuickTime Motion JPEG B segment.");
        }

        var remaining = source[offset..];
        var payload = JpegHeader.ReadSegment(ref remaining);
        end = source.Length - remaining.Length;
        return payload;
    }
}
