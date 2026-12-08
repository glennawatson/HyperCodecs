// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.JpegLs;
using static HyperCodecs.Tests.JpegLsTestStream;

namespace HyperCodecs.Tests;

/// <summary>Checks how the JPEG-LS entropy decoder handles damaged codes, padding, byte stuffing and restart markers.</summary>
public sealed class JpegLsEntropyTests
{
    /// <summary>The number of bytes in an output buffer that holds a small image.</summary>
    private const int BufferBytes = 64;

    /// <summary>The width of the row whose run code fills one escaped byte.</summary>
    private const int EscapedRunWidth = 12;

    /// <summary>The number of row buffers that prediction uses.</summary>
    private const int RowBuffers = 2;

    /// <summary>The marker code of the second restart marker, which follows the first.</summary>
    private const byte SecondRestart = 0xD1;

    /// <summary>The width of the image whose run runs past the row.</summary>
    private const int RunWidth = 4;

    /// <summary>The height of the image whose run runs past the row.</summary>
    private const int RunHeight = 2;

    /// <summary>The coded bytes of a run that is longer than its row.</summary>
    private static readonly byte[] RunPastRow = [0xC4, 0x9D];

    /// <summary>The coded bytes of a code that is longer than the Golomb limit.</summary>
    private static readonly byte[] EndlessCode = [0, 0, 0];

    /// <summary>The coded bytes of an escape code whose residual is outside the sample range.</summary>
    private static readonly byte[] ResidualOutsideRange = [0, 0, 1, 0xFF, 0];

    /// <summary>The coded bytes of a sample followed by a set padding bit.</summary>
    private static readonly byte[] SetPaddingBit = [0, 9];

    /// <summary>The coded bytes of a scan that ends exactly at an escaped byte.</summary>
    private static readonly byte[] EscapedEnd = [0xFF, 0];

    /// <summary>The pixel that a full run of black decodes to.</summary>
    private static readonly byte[] BlackPixel = [0, 0, 0, byte.MaxValue];

    /// <summary>The coded bytes of a run that fills the row.</summary>
    private static readonly byte[] FullRun = [0x80];

    /// <summary>Checks that codes and padding that a valid stream cannot hold are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedEntropyData_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] streams =
        [
            GreyScan(1, 1, EndlessCode),
            GreyScan(1, 1, ResidualOutsideRange),
            GreyScan(1, 1, SetPaddingBit),
            GreyScan(RunWidth, RunHeight, RunPastRow),
        ];
        foreach (var stream in streams)
        {
            await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that restart markers that are wrong or missing between rows are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RestartMarkerOutOfSequenceOrMissing_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var header = Join(StartOfImage, Frame(RunHeight, 1, 1), Segment(RestartIntervalCode, 0, 1), SingleScan(1));
        byte[][] streams =
        [
            Join(header, [SampleOne, Prefix, SecondRestart, SampleOne], EndOfImage),
            Join(header, [SampleOne, Prefix, Prefix]),
        ];
        foreach (var stream in streams)
        {
            await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a scan that ends on an escaped byte, and a run that fills its row, are decoded.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_EscapedByteAndFullRun_ProducesTheImage(CancellationToken cancellationToken)
    {
        var escaped = GreyScan(EscapedRunWidth, 1, EscapedEnd);
        var run = GreyScan(1, 1, FullRun);
        var output = new byte[ImageSizeBytes(1)];
        var row = new byte[ImageSizeBytes(EscapedRunWidth)];
        await Assert.That(JpegLsImage.Decode(escaped, row, cancellationToken)).IsEqualTo(new(EscapedRunWidth, 1));
        await Assert.That(row.Chunk(sizeof(uint)).All(static pixel => pixel.SequenceEqual(BlackPixel))).IsTrue();
        await Assert.That(JpegLsImage.Decode(run, output, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(output).IsEquivalentTo(BlackPixel);
    }

    /// <summary>Checks that prediction rows that cannot fit in one buffer are refused, and that smaller ones get their size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetBufferLength_RowsBeyondTheArrayLimit_Throws()
    {
        const int Channels = 3;
        const int Stride = 10;
        await Assert.That(static () => JpegLsScanDecoder.GetBufferLength(int.MaxValue, Channels)).Throws<InvalidDataException>();
        await Assert.That(JpegLsScanDecoder.GetBufferLength(Stride, Channels)).IsEqualTo(Stride * Channels * RowBuffers);
    }

    /// <summary>Makes a stream of one grey component with the given scan data.</summary>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <param name="data">The coded scan bytes.</param>
    /// <returns>The stream.</returns>
    private static byte[] GreyScan(int width, int height, byte[] data) =>
        Join(StartOfImage, Frame(height, width, 1), SingleScan(1), data, EndOfImage);

    /// <summary>Gets the number of bytes of a packed image with the given number of pixels.</summary>
    /// <param name="pixels">The number of pixels.</param>
    /// <returns>The byte count.</returns>
    private static int ImageSizeBytes(int pixels) => pixels * sizeof(uint);
}
