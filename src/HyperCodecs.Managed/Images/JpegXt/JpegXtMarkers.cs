// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.JpegXt;

/// <summary>Finds JPEG XT boxes without treating marker bytes in segment data or scans as APP11.</summary>
internal static class JpegXtMarkers
{
    /// <summary>The JPEG extension application marker.</summary>
    private const byte ApplicationMarker = 0xEB;

    /// <summary>The start-of-scan marker.</summary>
    private const byte StartOfScan = 0xDA;

    /// <summary>The end-of-image marker.</summary>
    private const byte EndOfImage = 0xD9;

    /// <summary>The first JPEG restart marker.</summary>
    private const byte FirstRestart = 0xD0;

    /// <summary>The last JPEG restart marker.</summary>
    private const byte LastRestart = 0xD7;

    /// <summary>The minimum search interval between cancellation checks.</summary>
    private const int ScanSearchBytes = 65_536;

    /// <summary>Reads recognized extension boxes and records legacy JPEG-HDR marker use.</summary>
    /// <param name="source">The complete JPEG codestream.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>The validated extensions, or null for ordinary JPEG.</returns>
    /// <exception cref="InvalidDataException">A required JPEG marker is missing.</exception>
    internal static JpegXtExtensions? Read(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!JpegHeader.Matches(source.Span))
        {
            throw new InvalidDataException("Missing JPEG start-of-image marker.");
        }

        if (!MayHaveExtensions(source.Span, cancellationToken))
        {
            return null;
        }

        JpegXtExtensions? extensions = null;
        var offset = sizeof(ushort);
        var inScan = false;
        while (offset < source.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = ReadMarker(source.Span, ref offset, inScan, cancellationToken);
            if (marker == EndOfImage)
            {
                extensions?.Complete(cancellationToken);
                return extensions;
            }

            if (IsStandalone(marker))
            {
                continue;
            }

            var segment = ReadSegment(source, ref offset);
            if (marker == ApplicationMarker)
            {
                ReadApplication(segment, source.Length, ref extensions);
            }

            inScan = marker == StartOfScan;
        }

        throw new InvalidDataException("Missing JPEG end-of-image marker.");
    }

    /// <summary>Checks for a possible APP11 marker without walking JPEG segments.</summary>
    /// <param name="source">The JPEG codestream.</param>
    /// <param name="cancellationToken">Cancels a long search.</param>
    /// <returns>Whether to walk the actual markers and scan boundaries.</returns>
    private static bool MayHaveExtensions(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> pattern = [byte.MaxValue, ApplicationMarker];
        while (source.Length >= pattern.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(ScanSearchBytes, source.Length);
            if (source[..count].IndexOf(pattern) >= 0)
            {
                return true;
            }

            source = source[(count - 1)..];
        }

        return false;
    }

    /// <summary>Reads a marker, skipping stuffed bytes and restart markers inside scans.</summary>
    /// <param name="source">The JPEG codestream.</param>
    /// <param name="offset">The current byte offset.</param>
    /// <param name="inScan">Whether the bytes belong to entropy-coded scan data.</param>
    /// <param name="cancellationToken">Cancels searches in long scans.</param>
    /// <returns>The marker code.</returns>
    /// <exception cref="InvalidDataException">A JPEG marker or scan is truncated or invalid.</exception>
    private static byte ReadMarker(ReadOnlySpan<byte> source, ref int offset, bool inScan, CancellationToken cancellationToken)
    {
        do
        {
            if (inScan)
            {
                offset = FindScanMarker(source, offset, cancellationToken);
            }

            // The caller only reads while bytes remain, and the scan search returns the position of a prefix byte.
            if (source[offset] != byte.MaxValue)
            {
                throw new InvalidDataException("Invalid JPEG marker.");
            }

            do
            {
                offset++;
            }
            while (offset < source.Length && source[offset] == byte.MaxValue);

            if (offset == source.Length)
            {
                throw new InvalidDataException("Truncated JPEG marker.");
            }

            var marker = source[offset];
            offset++;
            if (!inScan || !IsScanEscape(marker))
            {
                return marker;
            }
        }
        while (offset < source.Length);

        throw new InvalidDataException("Truncated JPEG scan.");
    }

    /// <summary>Gets the offset of the next possible marker in entropy data.</summary>
    /// <param name="source">The JPEG codestream.</param>
    /// <param name="offset">The first byte to search.</param>
    /// <param name="cancellationToken">Cancels a long search.</param>
    /// <returns>The marker prefix offset.</returns>
    /// <exception cref="InvalidDataException">The JPEG scan ends without a following marker.</exception>
    private static int FindScanMarker(ReadOnlySpan<byte> source, int offset, CancellationToken cancellationToken)
    {
        while (offset < source.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(ScanSearchBytes, source.Length - offset);
            var index = source.Slice(offset, count).IndexOf(byte.MaxValue);
            if (index >= 0)
            {
                return offset + index;
            }

            offset += count;
        }

        throw new InvalidDataException("Truncated JPEG scan.");
    }

    /// <summary>Tests whether this marker has no associated length field.</summary>
    /// <param name="marker">The marker code.</param>
    /// <returns>Whether the marker stands alone.</returns>
    private static bool IsStandalone(byte marker) => marker == 1 || marker is >= FirstRestart and <= LastRestart;

    /// <summary>Tests for entropy byte stuffing or an in-scan standalone marker.</summary>
    /// <param name="marker">The marker code or escape byte.</param>
    /// <returns>Whether the JPEG scan continues after this byte.</returns>
    private static bool IsScanEscape(byte marker) => marker == 0 || IsStandalone(marker);

    /// <summary>Reads an argument segment and advances past it.</summary>
    /// <param name="source">The JPEG codestream.</param>
    /// <param name="offset">The offset of the segment length.</param>
    /// <returns>The segment payload.</returns>
    /// <exception cref="InvalidDataException">The marker length is truncated or invalid.</exception>
    private static ReadOnlyMemory<byte> ReadSegment(ReadOnlyMemory<byte> source, ref int offset)
    {
        if (source.Length - offset < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JPEG marker length.");
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(source.Span[offset..]);
        if (length < sizeof(ushort) || length > source.Length - offset)
        {
            throw new InvalidDataException("Invalid JPEG marker length.");
        }

        var payload = source.Slice(offset + sizeof(ushort), length - sizeof(ushort));
        offset += length;
        return payload;
    }

    /// <summary>Reads a JPEG XT or JPEG-HDR segment; unrelated APP11 data is ignored.</summary>
    /// <param name="segment">The APP11 payload.</param>
    /// <param name="sourceLength">The total length of the JPEG codestream.</param>
    /// <param name="extensions">The extensions collected so far.</param>
    private static void ReadApplication(ReadOnlyMemory<byte> segment, int sourceLength, ref JpegXtExtensions? extensions)
    {
        var bytes = segment.Span;
        if (bytes.StartsWith("JP"u8))
        {
            JpegXtPackets.Read(segment, sourceLength, ref extensions);
        }
        else if (bytes.StartsWith("DD\0\u0001"u8) || bytes.StartsWith("DD\0\u0002"u8) || bytes.StartsWith("HDR_RI "u8))
        {
            (extensions ??= new()).HasLegacyHighDynamicRange = true;
        }
    }
}
