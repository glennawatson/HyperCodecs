// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Mjpeg;

/// <summary>Reads the QuickTime Motion JPEG A field bounds in its JPEG APP1 marker.</summary>
internal static class MotionJpegApplication1
{
    /// <summary>The APP1 payload length through the original start-of-frame offset.</summary>
    private const int MinimumHeader = 32;

    /// <summary>Finds and validates the field's APP1 data without reading its entropy-coded bytes.</summary>
    /// <param name="source">The packet bytes beginning at a JPEG start-of-image marker.</param>
    /// <param name="token">Cancels the header scan.</param>
    /// <returns>The declared fields within the remaining packet bytes.</returns>
    /// <exception cref="InvalidDataException">The field or APP1 marker is malformed or missing.</exception>
    internal static MotionJpegFieldBounds Read(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var size = source.Length;
        if (JpegHeader.ReadMarker(ref source) != JpegMarker.StartOfImage)
        {
            throw new InvalidDataException("A QuickTime Motion JPEG A field must start with a JPEG SOI marker.");
        }

        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var marker = JpegHeader.ReadMarker(ref source);
            if (marker is JpegMarker.StartOfScan or JpegMarker.EndOfImage)
            {
                break;
            }

            var payload = JpegHeader.ReadSegment(ref source);
            if (marker != JpegMarker.Application1 || payload.Length < MotionJpegFieldBounds.SizeOffset || !payload[sizeof(uint)..].StartsWith("mjpg"u8))
            {
                continue;
            }

            if (payload.Length < MinimumHeader)
            {
                throw new InvalidDataException("A QuickTime Motion JPEG A field header is truncated.");
            }

            return MotionJpegFieldBounds.Read(payload, size, size - source.Length);
        }

        throw new InvalidDataException("A QuickTime Motion JPEG A field is missing its APP1 marker.");
    }
}
