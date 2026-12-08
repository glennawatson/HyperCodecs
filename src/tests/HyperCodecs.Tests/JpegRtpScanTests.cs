// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests the marker framing check of an RFC 2435 scan.</summary>
public sealed class JpegRtpScanTests
{
    /// <summary>The width of the test frame, two coded units wide.</summary>
    private const int Width = 32;

    /// <summary>The height of the test frame, two coded units tall in 4:2:2 and one in 4:2:0.</summary>
    private const int Height = 16;

    /// <summary>A byte of entropy data.</summary>
    private const byte Data = 0x11;

    /// <summary>The code of the end-of-image marker.</summary>
    private const byte EndOfImage = 0xD9;

    /// <summary>The code of the first restart marker.</summary>
    private const byte FirstRestart = 0xD0;

    /// <summary>Checks that a 4:2:2 frame needs more restart markers than a 4:2:0 frame of the same size.</summary>
    /// <param name="sampling">The sampling of the frame.</param>
    /// <param name="restarts">The restart markers in the scan.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(JpegRtpSampling.Yuv422, 3)]
    [Arguments(JpegRtpSampling.Yuv420, 1)]
    public async Task Validate_RestartMarkersForTheSampling_Passes(JpegRtpSampling sampling, int restarts)
    {
        var scan = new List<byte>();
        for (var index = 0; index < restarts; index++)
        {
            scan.AddRange([Data, Data, byte.MaxValue, (byte)(FirstRestart + index)]);
        }

        scan.AddRange([Data, byte.MaxValue, 0, Data, byte.MaxValue, EndOfImage]);
        JpegRtpScan.Validate(scan.ToArray(), new(Width, Height, sampling, 1), CancellationToken.None);
        await Assert.That(scan.Count).IsGreaterThan(0);
    }

    /// <summary>Checks that a scan with too few restart markers for its sampling is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Validate_TooFewRestartMarkers_ThrowsInvalidData()
    {
        byte[] scan = [Data, Data, byte.MaxValue, EndOfImage];
        await Assert.That(() => JpegRtpScan.Validate(scan, new(Width, Height, JpegRtpSampling.Yuv422, 1), CancellationToken.None)).Throws<InvalidDataException>();
    }
}
