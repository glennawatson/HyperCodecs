// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.JpegLs;
using static HyperCodecs.Tests.JpegLsTestStream;

namespace HyperCodecs.Tests;

/// <summary>Checks the validation of a JPEG-LS scan header and of the coding parameters it selects.</summary>
public sealed class JpegLsScanTests
{
    /// <summary>The size of the output buffer.</summary>
    private const int BufferBytes = 64;

    /// <summary>The line interleave mode.</summary>
    private const byte LineInterleave = 1;

    /// <summary>An interleave mode that the standard does not define.</summary>
    private const byte UnknownInterleave = 3;

    /// <summary>A point transform equal to the precision of the frame.</summary>
    private const byte FullPointTransform = 8;

    /// <summary>An allowed error that is larger than half the sample range.</summary>
    private const byte LargeNear = 128;

    /// <summary>Checks that a scan header that breaks the standard is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InvalidScanHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] scans =
        [
            Segment(ScanCode),
            Segment(ScanCode, 0, 0, 0, 0),
            Scan(0, 0, 0, 1, 1),
            Segment(ScanCode, 1, 1, 0, 0, 0),
            Scan(0, LineInterleave, 0, 1),
            Scan(0, 0, 0, RedGreenBlue),
            Scan(0, UnknownInterleave, 0, RedGreenBlue),
            Scan(0, 0, FullPointTransform, 1),
            Scan(LargeNear, 0, 0, 1),
            Scan(0, LineInterleave, 0, Red, Red, Green),
        ];
        foreach (var scan in scans)
        {
            var stream = Join(StartOfImage, Frame(1, 1, RedGreenBlue), scan, [SampleOne], EndOfImage);
            await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a scan with a mapping table is reported as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ScanWithMappingTable_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var stream = Join(StartOfImage, Frame(1, 1, 1), Segment(ScanCode, 1, 1, 1, 0, 0, 0), [SampleOne], EndOfImage);
        await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<NotSupportedException>();
    }
}
