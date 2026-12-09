// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks how an H.263 elementary stream is indexed and read.</summary>
public sealed class H263ElementaryContainerTests
{
    /// <summary>The width of a QCIF picture.</summary>
    private const int QcifWidth = 176;

    /// <summary>The height of a QCIF picture.</summary>
    private const int QcifHeight = 144;

    /// <summary>The width of a CIF picture.</summary>
    private const int CifWidth = 352;

    /// <summary>The height of a CIF picture.</summary>
    private const int CifHeight = 288;

    /// <summary>The quantizer of the pictures.</summary>
    private const int Quantizer = 6;

    /// <summary>The bytes a start code and a few header bytes take.</summary>
    private const int ShortHeaderBytes = 4;

    /// <summary>The allowed difference between times.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The bytes that the reported length of a stream exceeds what it holds.</summary>
    private const int Overstatement = 100;

    /// <summary>Checks that a stream that begins with a predicted picture is not recognized.</summary>
    /// <param name="cancellationToken">Cancels writing the pictures.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_FirstPictureIsPredicted_GivesNull(CancellationToken cancellationToken)
    {
        var encoder = new H263Encoder(QcifWidth, QcifHeight, Quantizer);
        var first = Picture(encoder, true, 0, cancellationToken);
        var second = Picture(encoder, false, 1, cancellationToken);
        await Assert.That(first.Length).IsGreaterThan(0);
        await using var input = new MemoryStream(second, writable: false);
        await Assert.That(H263ElementaryContainer.TryOpen(input)).IsNull();
        await Assert.That(input.Position).IsEqualTo(0L);
    }

    /// <summary>Checks that a stream whose first header needs an optional mode is not recognized.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_HeaderThatNeedsAnOptionalMode_GivesNull()
    {
        await using var input = new MemoryStream([0x00, 0x00, 0x80, 0x02, 0x08, 0x02, 0x80, 0x00]);
        await Assert.That(H263ElementaryContainer.TryOpen(input)).IsNull();
    }

    /// <summary>Checks that a stream with an invalid picture type marker is not recognized.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_InvalidTypeMarker_GivesNull()
    {
        await using var input = new MemoryStream([0x00, 0x00, 0x80, 0x00, 0x08, 0x02, 0x00, 0x00]);
        await Assert.That(H263ElementaryContainer.TryOpen(input)).IsNull();
    }

    /// <summary>Checks that a stream whose first header is cut short is not recognized.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_TruncatedHeader_GivesNull()
    {
        await using var input = new MemoryStream([0, 0, 0x80, 0], writable: false);
        await Assert.That(H263ElementaryContainer.TryOpen(input)).IsNull();
    }

    /// <summary>Checks that a predicted picture that changes size without the extended header makes the stream unrecognized.</summary>
    /// <param name="cancellationToken">Cancels writing the pictures.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_PredictedPictureChangesSize_GivesNull(CancellationToken cancellationToken)
    {
        var small = Picture(new(QcifWidth, QcifHeight, Quantizer), true, 0, cancellationToken);
        var large = new H263Encoder(CifWidth, CifHeight, Quantizer);
        _ = Picture(large, CifWidth, CifHeight, true, 0, cancellationToken);
        var predicted = Picture(large, CifWidth, CifHeight, false, 1, cancellationToken);
        await using var input = new MemoryStream([.. small, .. predicted], writable: false);
        await Assert.That(H263ElementaryContainer.TryOpen(input)).IsNull();
    }

    /// <summary>Checks that two pictures with the same clock value are a whole clock cycle apart.</summary>
    /// <param name="cancellationToken">Cancels writing the pictures.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The stream was not recognized.</exception>
    [Test]
    public async Task TryOpen_RepeatedClockValue_SpacesThePicturesByAFullCycle(CancellationToken cancellationToken)
    {
        const double ClockCycle = 256D * 1_001D / 30_000D;
        var picture = Picture(new(QcifWidth, QcifHeight, Quantizer), true, 0, cancellationToken);
        await using var input = new MemoryStream([.. picture, .. picture], writable: false);
        using var container = H263ElementaryContainer.TryOpen(input) ?? throw new InvalidOperationException("The stream was not recognized.");
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Duration).IsEqualTo(ClockCycle).Within(Tolerance);
    }

    /// <summary>Checks that a stream longer than one packet can hold is not recognized.</summary>
    /// <param name="cancellationToken">Cancels writing the picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_PictureLongerThanAPacket_GivesNull(CancellationToken cancellationToken)
    {
        var picture = Picture(new(QcifWidth, QcifHeight, Quantizer), true, 0, cancellationToken);
        await using var input = new OverstatedLengthStream(new(picture, writable: false), Array.MaxLength + 1L);
        await Assert.That(H263ElementaryContainer.TryOpen(input)).IsNull();
    }

    /// <summary>Checks that a stream that holds fewer bytes than its length says gives no packet for the missing part.</summary>
    /// <param name="cancellationToken">Cancels writing the picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The stream was not recognized.</exception>
    [Test]
    public async Task ReadPacket_StreamEndsEarly_ReturnsFalse(CancellationToken cancellationToken)
    {
        var picture = Picture(new(QcifWidth, QcifHeight, Quantizer), true, 0, cancellationToken);
        await using var input = new OverstatedLengthStream(new(picture, writable: false), picture.Length + Overstatement);
        using var container = H263ElementaryContainer.TryOpen(input) ?? throw new InvalidOperationException("The stream was not recognized.");
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(packet.Length).IsEqualTo(0);
        await Assert.That(picture.Length).IsGreaterThan(ShortHeaderBytes);
    }

    /// <summary>Writes one picture.</summary>
    /// <param name="encoder">The encoder.</param>
    /// <param name="intra">Whether the picture is independent.</param>
    /// <param name="shade">The luma shade, which makes consecutive pictures differ.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The coded picture.</returns>
    private static byte[] Picture(H263Encoder encoder, bool intra, byte shade, CancellationToken cancellationToken) =>
        Picture(encoder, QcifWidth, QcifHeight, intra, shade, cancellationToken);

    /// <summary>Writes one picture of a given size.</summary>
    /// <param name="encoder">The encoder.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="intra">Whether the picture is independent.</param>
    /// <param name="shade">The luma shade, which makes consecutive pictures differ.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The coded picture.</returns>
    private static byte[] Picture(H263Encoder encoder, int width, int height, bool intra, byte shade, CancellationToken cancellationToken)
    {
        var frame = new VideoFrame(width, height, 0);
        frame.Y.AsSpan().Fill((byte)(shade * Quantizer));
        var destination = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(frame, intra, destination, cancellationToken);
        return destination.WrittenSpan.ToArray();
    }
}
