// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks malformed arithmetic entropy data and conditioning tables.</summary>
public sealed class JpegArithmeticErrorTests
{
    /// <summary>The width and height of the test image.</summary>
    private const int Block = 8;

    /// <summary>The lower conditioning bound that exceeds the upper one.</summary>
    private const byte InvertedBounds = 0x01;

    /// <summary>The conditioning value for the average table.</summary>
    private const byte AverageBounds = 0x10;

    /// <summary>The marker of a stuffed byte stream with no marker after the scan.</summary>
    private const string NoMarker = "6304F69562E168FE4199EA1FB201B061";

    /// <summary>The bytes whose decisions run out of input.</summary>
    private const string RunsOut = "BFEFA9";

    /// <summary>The bytes whose decisions exceed the magnitude range.</summary>
    private const string TooLarge = "CF988911A6F04E39FD2959E095454C67";

    /// <summary>The bytes whose decisions skip past the last coefficient.</summary>
    private const string LongRun = "EA2CFA";

    /// <summary>Rejects arithmetic entropy data that is cut, unterminated or out of range.</summary>
    /// <param name="entropy">The hexadecimal entropy bytes.</param>
    /// <param name="tail">The hexadecimal bytes after the entropy.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the data is rejected.</returns>
    [Test]
    [Arguments(NoMarker, "")]
    [Arguments(RunsOut, "")]
    [Arguments(RunsOut, "FF")]
    [Arguments(TooLarge, "FFD9")]
    [Arguments(LongRun, "FFD9")]
    public async Task Decode_BadEntropy_ThrowsInvalidData(string entropy, string tail, CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame9, Block, Block),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            Convert.FromHexString(entropy),
            Convert.FromHexString(tail));
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects conditioning segments that are empty, odd or select a table that does not exist.</summary>
    /// <param name="payload">The hexadecimal conditioning payload.</param>
    /// <returns>A task that completes after the segment is rejected.</returns>
    [Test]
    [Arguments("")]
    [Arguments("00")]
    [Arguments("0401")]
    [Arguments("2001")]
    [Arguments("1000")]
    [Arguments("1040")]
    public async Task Define_InvalidConditioning_ThrowsInvalidData(string payload)
    {
        var bytes = payload.Length == 0 ? [] : Convert.FromHexString(payload);
        await Assert.That(() => DefineConditioning(bytes)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an average conditioning range whose lower bound is above its upper bound.</summary>
    /// <returns>A task that completes after the range is rejected.</returns>
    [Test]
    public async Task Define_InvertedAverageBounds_ThrowsInvalidData() =>
        await Assert.That(static () => DefineConditioning([0x00, InvertedBounds])).Throws<InvalidDataException>();

    /// <summary>Accepts a valid average range.</summary>
    /// <returns>A task that completes after the range is applied.</returns>
    [Test]
    public async Task Define_ValidAverageBounds_UpdatesTable()
    {
        var table = new JpegArithmeticCondition[JpegArithmeticCondition.Destinations];
        JpegArithmeticCondition.Define([0x00, AverageBounds], table);
        await Assert.That(table[0].UpperDifferenceBound).IsEqualTo(1 << (AverageBounds >> JpegHeader.NibbleBits) >> 1);
    }

    /// <summary>Accepts the first and last detail thresholds.</summary>
    /// <param name="threshold">The threshold.</param>
    /// <returns>A task that completes after the threshold is applied.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(JpegDiscreteCosineTransformOrder.Coefficients - 1)]
    public async Task Define_ValidDetailThreshold_UpdatesTable(int threshold)
    {
        var table = new JpegArithmeticCondition[JpegArithmeticCondition.Destinations];
        JpegArithmeticCondition.Define([0x10, (byte)threshold], table);
        await Assert.That(table[0].MagnitudeContextThreshold).IsEqualTo(threshold);
    }

    /// <summary>Applies a conditioning payload to a fresh table.</summary>
    /// <param name="payload">The payload.</param>
    private static void DefineConditioning(byte[] payload)
    {
        var table = new JpegArithmeticCondition[JpegArithmeticCondition.Destinations];
        JpegArithmeticCondition.Define(payload, table);
    }
}
