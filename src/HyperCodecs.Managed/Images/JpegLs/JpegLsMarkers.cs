// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Reads T.87 marker segments independently of the coded scan bytes.</summary>
internal ref struct JpegLsMarkers
{
    /// <summary>The marker introducer.</summary>
    internal const byte Prefix = 0xFF;

    /// <summary>The first marker of an image.</summary>
    internal const byte StartOfImage = 0xD8;

    /// <summary>The last marker of an image.</summary>
    internal const byte EndOfImage = 0xD9;

    /// <summary>The JPEG-LS frame marker, SOF55.</summary>
    internal const byte Frame = 0xF7;

    /// <summary>The scan header marker.</summary>
    internal const byte Scan = 0xDA;

    /// <summary>The preset parameters and mapping table marker.</summary>
    internal const byte Preset = 0xF8;

    /// <summary>The restart interval marker.</summary>
    internal const byte RestartInterval = 0xDD;

    /// <summary>The marker that defines the image height immediately after the first scan.</summary>
    internal const byte DefineHeight = 0xDC;

    /// <summary>The first restart marker in the cycle.</summary>
    internal const byte FirstRestart = 0xD0;

    /// <summary>The top bit distinguishes a marker from the byte after a coded FF.</summary>
    internal const byte MarkerBit = 0x80;

    /// <summary>The application marker used for SPIFF and HP colour transforms.</summary>
    internal const byte Application8 = 0xE8;

    /// <summary>The last restart marker in the cycle.</summary>
    private const byte LastRestart = 0xD7;

    /// <summary>The first application marker.</summary>
    private const byte FirstApplication = 0xE0;

    /// <summary>The last application marker.</summary>
    private const byte LastApplication = 0xEF;

    /// <summary>The comment marker.</summary>
    private const byte Comment = 0xFE;

    /// <summary>The bytes examined between cancellation checks when skipping a scan.</summary>
    private const int SearchBlockLength = 16_384;

    /// <summary>The image bytes beginning at the next marker.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>Initializes a new instance of the <see cref="JpegLsMarkers"/> struct.</summary>
    /// <param name="source">The image starting with SOI.</param>
    /// <exception cref="InvalidDataException">The SOI marker is missing.</exception>
    internal JpegLsMarkers(ReadOnlySpan<byte> source)
    {
        if (!HasStartOfImage(source))
        {
            throw new InvalidDataException("The JPEG-LS start of image marker is missing.");
        }

        _remaining = source[sizeof(ushort)..];
    }

    /// <summary>Gets or sets the next marker, or the coded bytes after a scan header.</summary>
    internal ReadOnlySpan<byte> Remaining
    {
        readonly get => _remaining;
        set => _remaining = value;
    }

    /// <summary>Checks for a JPEG-LS frame without claiming other JPEG formats.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels marker scanning.</param>
    /// <returns>Whether SOF55 precedes the first scan.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (!HasStartOfImage(source))
        {
            return false;
        }

        var remaining = source[sizeof(ushort)..];
        while (TryReadMarker(ref remaining, out var marker))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (marker == Frame)
            {
                return true;
            }

            var length = SegmentLength(remaining);
            if ((!IsApplication(marker) && marker is not (Preset or RestartInterval)) || length == 0)
            {
                return false;
            }

            remaining = remaining[length..];
        }

        return false;
    }

    /// <summary>Tests whether a marker carries application data or a comment.</summary>
    /// <param name="marker">The marker code.</param>
    /// <returns>Whether the segment can be skipped.</returns>
    internal static bool IsApplication(byte marker) =>
        marker is >= FirstApplication and <= LastApplication or Comment;

    /// <summary>Reads a required marker.</summary>
    /// <returns>The marker code, without the prefix.</returns>
    /// <exception cref="InvalidDataException">A marker is missing.</exception>
    internal byte ReadMarker() => TryReadMarker(ref _remaining, out var marker)
        ? marker
        : throw new InvalidDataException("A JPEG-LS marker is missing or truncated.");

    /// <summary>Reads a complete length-prefixed segment.</summary>
    /// <returns>The segment payload.</returns>
    /// <exception cref="InvalidDataException">The segment's length is invalid.</exception>
    internal ReadOnlySpan<byte> ReadSegment()
    {
        var length = SegmentLength(_remaining);
        if (length == 0)
        {
            throw new InvalidDataException("A JPEG-LS marker segment has an invalid length.");
        }

        var payload = _remaining[sizeof(ushort)..length];
        _remaining = _remaining[length..];
        return payload;
    }

    /// <summary>Finds the first non-restart marker after coded scan bytes.</summary>
    /// <param name="cancellationToken">Cancels inspection of the scan.</param>
    /// <returns>The marker code, with the reader positioned directly after it.</returns>
    /// <exception cref="InvalidDataException">The scan does not end in a marker.</exception>
    internal byte SkipCodedScan(CancellationToken cancellationToken)
    {
        while (_remaining.Length >= sizeof(ushort))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var block = _remaining[..Math.Min(_remaining.Length, SearchBlockLength)];
            var index = block.IndexOf(Prefix);
            if (index < 0)
            {
                _remaining = _remaining[block.Length..];
                continue;
            }

            _remaining = _remaining[index..];
            if (_remaining.Length == 1)
            {
                break;
            }

            if (_remaining[1] < MarkerBit)
            {
                _remaining = _remaining[sizeof(ushort)..];
                continue;
            }

            var marker = ReadMarker();
            if (marker is < FirstRestart or > LastRestart)
            {
                return marker;
            }
        }

        throw new InvalidDataException("The JPEG-LS coded scan has no terminating marker.");
    }

    /// <summary>Tests the SOI signature without inspecting other markers.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether SOI is present.</returns>
    private static bool HasStartOfImage(ReadOnlySpan<byte> source) =>
        source.Length >= sizeof(ushort) && source[0] == Prefix && source[1] == StartOfImage;

    /// <summary>Consumes an FF-prefixed marker including any fill bytes.</summary>
    /// <param name="remaining">The bytes starting at the marker.</param>
    /// <param name="marker">The marker code.</param>
    /// <returns>Whether the marker is complete.</returns>
    private static bool TryReadMarker(ref ReadOnlySpan<byte> remaining, out byte marker)
    {
        marker = 0;
        if (remaining.IsEmpty || remaining[0] != Prefix)
        {
            return false;
        }

        var index = remaining.IndexOfAnyExcept(Prefix);
        if (index < 0 || remaining[index] == 0)
        {
            return false;
        }

        marker = remaining[index];
        remaining = remaining[(index + 1)..];
        return true;
    }

    /// <summary>Checks whether a complete marker segment fits the source.</summary>
    /// <param name="remaining">The bytes starting at the length.</param>
    /// <returns>The segment length, or zero if the segment is invalid.</returns>
    private static int SegmentLength(ReadOnlySpan<byte> remaining)
    {
        if (remaining.Length < sizeof(ushort))
        {
            return 0;
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(remaining);
        return length >= sizeof(ushort) && length <= remaining.Length ? length : 0;
    }
}
