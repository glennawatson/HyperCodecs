// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests the APP1 header scan of a QuickTime Motion JPEG A field.</summary>
public sealed class MotionJpegApplication1Tests
{
    /// <summary>The second byte of a start-of-image marker.</summary>
    private const byte StartOfImage = 0xD8;

    /// <summary>The second byte of an end-of-image marker.</summary>
    private const byte EndOfImage = 0xD9;

    /// <summary>The second byte of an APP1 marker.</summary>
    private const byte Application1 = 0xE1;

    /// <summary>The length word of an APP1 segment that holds eight payload bytes.</summary>
    private const byte ShortSegmentLength = 10;

    /// <summary>Checks that data that does not start with a start-of-image marker is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoStartOfImage_ThrowsInvalidData()
    {
        byte[] source = [byte.MaxValue, EndOfImage];
        await Assert.That(() => MotionJpegApplication1.Read(source, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a field that ends before any APP1 marker is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EndOfImageBeforeApplication1_ThrowsInvalidData()
    {
        byte[] source = [byte.MaxValue, StartOfImage, byte.MaxValue, EndOfImage];
        await Assert.That(() => MotionJpegApplication1.Read(source, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an APP1 header that is cut short is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ShortApplication1Header_ThrowsInvalidData()
    {
        byte[] source = [byte.MaxValue, StartOfImage, byte.MaxValue, Application1, 0, ShortSegmentLength, 0, 0, 0, 0, (byte)'m', (byte)'j', (byte)'p', (byte)'g'];
        await Assert.That(() => MotionJpegApplication1.Read(source, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
