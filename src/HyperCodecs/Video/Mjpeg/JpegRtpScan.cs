// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mjpeg;

/// <summary>Checks byte stuffing and marker boundaries in an RFC 2435 scan.</summary>
internal static class JpegRtpScan
{
    /// <summary>The byte that introduces a JPEG marker or requires stuffing.</summary>
    internal const byte MarkerPrefix = byte.MaxValue;

    /// <summary>The size, in luma pixels, of a coded unit along the horizontal axis.</summary>
    private const int UnitWidth = 16;

    /// <summary>The number of luma lines in a 4:2:2 coded unit.</summary>
    private const int UnitHeight422 = 8;

    /// <summary>The number of luma lines in a 4:2:0 coded unit.</summary>
    private const int UnitHeight420 = 16;

    /// <summary>The first restart marker code.</summary>
    private const int FirstRestartMarker = 0xD0;

    /// <summary>The bit mask for the cycling restart marker number.</summary>
    private const int RestartIndexMask = 7;

    /// <summary>The end-of-image marker code.</summary>
    private const byte EndOfImage = 0xD9;

    /// <summary>The size of a marker without prefixed fill bytes.</summary>
    private const int MarkerBytes = 2;

    /// <summary>Checks one scan's T.81 marker framing and RFC 2435 section 3.1.9 restart sequence.</summary>
    /// <param name="scan">A baseline scan without its SOS marker or header.</param>
    /// <param name="format">The validated dimensions, chroma sampling, and restart interval.</param>
    /// <param name="cancellationToken">Cancels scan validation.</param>
    /// <exception cref="InvalidDataException">The scan contains a truncated, unexpected or misplaced marker.</exception>
    internal static void Validate(ReadOnlySpan<byte> scan, JpegRtpFrameFormat format, CancellationToken cancellationToken)
    {
        var expectedRestarts = CountRestartMarkers(format);
        var restarts = 0;
        var cursor = 0;
        while (cursor < scan.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relativePrefix = scan[cursor..].IndexOf(MarkerPrefix);
            if (relativePrefix < 0)
            {
                break;
            }

            var prefix = cursor + relativePrefix;
            cursor = ReadMarkerCode(scan, prefix, out var marker);
            if (marker == 0)
            {
                continue;
            }

            if (marker == EndOfImage && cursor == scan.Length && prefix > 0)
            {
                break;
            }

            CheckRestart(marker, restarts, expectedRestarts);
            restarts++;
        }

        if (restarts != expectedRestarts)
        {
            throw new InvalidDataException("The JPEG scan does not contain the declared number of restart markers.");
        }
    }

    /// <summary>Returns the position after the next marker or stuffed data byte.</summary>
    /// <param name="scan">The input scan.</param>
    /// <param name="prefix">The first 0xFF byte.</param>
    /// <param name="marker">Receives the marker code, or zero for a stuffed data byte.</param>
    /// <returns>The position after the code or stuffed byte.</returns>
    /// <exception cref="InvalidDataException">The prefix is truncated or has invalid stuffing.</exception>
    private static int ReadMarkerCode(ReadOnlySpan<byte> scan, int prefix, out byte marker)
    {
        var codes = scan[(prefix + 1)..];
        var offset = codes.IndexOfAnyExcept(MarkerPrefix);
        if (offset < 0)
        {
            throw new InvalidDataException("The JPEG scan ends with a truncated marker or stuffed byte.");
        }

        marker = codes[offset];
        if (marker == 0 && offset != 0)
        {
            throw new InvalidDataException("JPEG data bytes must be followed immediately by their stuffing byte.");
        }

        return prefix + offset + MarkerBytes;
    }

    /// <summary>Checks the next marker against the prescribed restart sequence.</summary>
    /// <param name="marker">The marker code in the scan.</param>
    /// <param name="restarts">The number of restart markers before this code.</param>
    /// <param name="expectedRestarts">The total number of restart markers in the scan.</param>
    /// <exception cref="InvalidDataException">The marker is not the next restart code at this point.</exception>
    private static void CheckRestart(byte marker, int restarts, int expectedRestarts)
    {
        if (restarts >= expectedRestarts || marker != FirstRestartMarker + (restarts & RestartIndexMask))
        {
            throw new InvalidDataException("The JPEG scan contains an unexpected marker.");
        }
    }

    /// <summary>Computes how many restarts precede a subsequent coded unit in the single scan.</summary>
    /// <param name="format">The scan's format.</param>
    /// <returns>The total number of restart markers.</returns>
    private static int CountRestartMarkers(JpegRtpFrameFormat format)
    {
        if (format.RestartInterval == 0)
        {
            return 0;
        }

        var unitHeight = format.Sampling == JpegRtpSampling.Yuv422 ? UnitHeight422 : UnitHeight420;
        return (((((format.Width - 1) / UnitWidth) + 1) * (((format.Height - 1) / unitHeight) + 1)) - 1) / format.RestartInterval;
    }
}
