// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg;

/// <summary>The effective height and position of any DNL segment after the first scan.</summary>
/// <param name="Height">The effective image height.</param>
/// <param name="MarkerEnd">The byte offset immediately after the DNL marker, or zero when absent.</param>
internal readonly record struct JpegLineCount(int Height, int MarkerEnd)
{
    /// <summary>Gets the encoded DNL marker word.</summary>
    private static ReadOnlySpan<byte> MarkerBytes => [0xFF, (byte)JpegMarker.DefineNumberOfLines];

    /// <summary>Checks whether the encoded bytes can contain a DNL marker.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether its marker bytes occur in the input.</returns>
    internal static bool MayHaveMarker(ReadOnlySpan<byte> source) => source.IndexOf(MarkerBytes) >= 0;

    /// <summary>Reads a DNL marker at the end of the first entropy-coded scan if present.</summary>
    /// <param name="source">The bytes beginning at the first scan's segment length.</param>
    /// <param name="length">The complete encoded image length.</param>
    /// <param name="height">The line count declared in the frame header, or zero.</param>
    /// <param name="cancellationToken">Cancels the scan boundary search.</param>
    /// <returns>The height to use for all scans.</returns>
    /// <exception cref="InvalidDataException">The frame requires a missing DNL segment or the segment has an invalid height.</exception>
    internal static JpegLineCount Read(ReadOnlySpan<byte> source, int length, int height, CancellationToken cancellationToken)
    {
        _ = JpegHeader.ReadSegment(ref source);
        var marker = FindFollowingMarker(ref source, cancellationToken);
        if (marker != JpegMarker.DefineNumberOfLines)
        {
            return height != 0
                ? new(height, 0)
                : throw new InvalidDataException("A JPEG with zero frame height requires DNL after its first scan.");
        }

        var markerEnd = length - source.Length;
        var segment = JpegHeader.ReadSegment(ref source);
        if (segment.Length < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JPEG number of lines.");
        }

        var lines = BinaryPrimitives.ReadUInt16BigEndian(segment);
        return lines != 0 ? new(lines, markerEnd) : throw new InvalidDataException("Invalid JPEG number of lines.");
    }

    /// <summary>Checks that a DNL encountered by the frame decoder is the one after the first scan.</summary>
    /// <param name="marker">The next decoded marker.</param>
    /// <param name="position">The offset after it.</param>
    /// <param name="expected">The offset recorded while reading the frame header.</param>
    /// <exception cref="InvalidDataException">The DNL marker appears at a position other than immediately after the first scan.</exception>
    internal static void ValidateMarker(JpegMarker marker, int position, int expected)
    {
        if (marker == JpegMarker.DefineNumberOfLines && position != expected)
        {
            throw new InvalidDataException("JPEG DNL must follow the first scan.");
        }
    }

    /// <summary>Walks entropy bytes, skipping stuffed bytes and restart markers.</summary>
    /// <param name="source">The unprocessed entropy bytes.</param>
    /// <param name="cancellationToken">Cancels boundary parsing.</param>
    /// <returns>The first non-restart marker after the scan, leaving its payload unread.</returns>
    /// <exception cref="InvalidDataException">The entropy-coded data ends without a following marker.</exception>
    private static JpegMarker FindFollowingMarker(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var prefix = source.IndexOf(byte.MaxValue);
            if (prefix < 0)
            {
                break;
            }

            source = source[prefix..];
            var offset = source.IndexOfAnyExcept(byte.MaxValue);
            if (offset < 0)
            {
                break;
            }

            var marker = (JpegMarker)source[offset];
            source = source[(offset + 1)..];
            if (marker != 0 && marker is not (>= JpegMarker.DefineRestart0 and <= JpegMarker.DefineRestart7))
            {
                return marker;
            }
        }

        throw new InvalidDataException("Missing JPEG marker after the first scan.");
    }
}
