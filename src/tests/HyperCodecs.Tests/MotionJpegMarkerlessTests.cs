// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests the offset-indexed segments of a QuickTime Motion JPEG B field.</summary>
public sealed class MotionJpegMarkerlessTests
{
    /// <summary>An offset that points into the header.</summary>
    private const uint InsideHeader = 8;

    /// <summary>An offset that points past the end of the field.</summary>
    private const uint PastField = 200;

    /// <summary>The position of the frame segment offset word.</summary>
    private const int FrameAt = 28;

    /// <summary>The bytes of a field header with no segments.</summary>
    private const int HeaderBytes = 64;

    /// <summary>Checks that a field with no frame segment offset is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoFrameSegmentOffset_ThrowsInvalidData()
    {
        var source = new byte[HeaderBytes];
        await Assert.That(() => Read(source)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a segment offset inside the header or past the field is refused.</summary>
    /// <param name="offset">The frame segment offset.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(InsideHeader)]
    [Arguments(PastField)]
    public async Task Read_OffsetOutsideTheField_ThrowsInvalidData(uint offset)
    {
        var source = new byte[HeaderBytes];
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(FrameAt), offset);
        await Assert.That(() => Read(source)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a field and drops the header, which a ref struct cannot carry out of a lambda.</summary>
    /// <param name="source">The field bytes.</param>
    private static void Read(byte[] source) => MotionJpegMarkerless.Read(source, out JpegHeader _, CancellationToken.None);
}
