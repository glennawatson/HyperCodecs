// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks lossless JPEG marker handling, prediction rules and sample range checks.</summary>
public sealed class JpegLosslessStreamTests
{
    /// <summary>The samples in one row of the test image.</summary>
    private const int Row = 8;

    /// <summary>The sampling that makes an interleaved unit too large.</summary>
    private const byte DenseSampling = 0x44;

    /// <summary>The restart interval that does not end on a row.</summary>
    private const int PartialRow = 3;

    /// <summary>The mid-range prediction at 8-bit precision.</summary>
    private const int InitialPrediction = 128;

    /// <summary>The Huffman symbol for a difference with eight magnitude bits.</summary>
    private const byte LargestCategory = 8;

    /// <summary>The magnitude bits of the largest positive 8-bit difference.</summary>
    private const string LargestMagnitude = "11111111";

    /// <summary>The prediction that uses the sample above.</summary>
    private const int Above = 2;

    /// <summary>The prediction that uses the sample above and left.</summary>
    private const int AboveLeft = 3;

    /// <summary>The prediction that adds half the vertical gradient to the left sample.</summary>
    private const int HalfVertical = 5;

    /// <summary>The sample stride used by the prediction tests.</summary>
    private const int Stride = 2;

    /// <summary>The left neighbour used by the prediction tests.</summary>
    private const ushort Left = 100;

    /// <summary>The upper neighbour used by the prediction tests.</summary>
    private const ushort Up = 60;

    /// <summary>The upper-left neighbour used by the prediction tests.</summary>
    private const ushort Diagonal = 20;

    /// <summary>The sample that follows the neighbours in the prediction tests.</summary>
    private const int Index = 3;

    /// <summary>Rejects streams that end early or contain markers a lossless frame cannot hold.</summary>
    /// <param name="scenario">The malformed layout.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(JpegLosslessScenario.MissingEnd)]
    [Arguments(JpegLosslessScenario.ExtraStart)]
    [Arguments(JpegLosslessScenario.ExtraFrame)]
    [Arguments(JpegLosslessScenario.IncompleteComponents)]
    [Arguments(JpegLosslessScenario.TooManySamples)]
    [Arguments(JpegLosslessScenario.PartialRowRestart)]
    [Arguments(JpegLosslessScenario.SampleAboveRange)]
    public async Task Decode_InvalidLossless_ThrowsInvalidData(JpegLosslessScenario scenario, CancellationToken cancellationToken)
    {
        var source = Build(scenario);
        var destination = new byte[Row * Row * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a raw read when a reconstructed sample exceeds the frame precision.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task DecodeRaw_SampleAboveRange_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Build(JpegLosslessScenario.SampleAboveRange);
        await Assert.That(() => JpegLossless.DecodeRaw(source, new ushort[1], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a raw read of a frame that is not lossless.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    public async Task DecodeRaw_BaselineFrame_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = JpegTestStream.BaselineGray(Row, Row, JpegTestStream.Entropy("00"));
        await Assert.That(() => JpegLossless.DecodeRaw(source, new ushort[Row * Row], cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks the predictors that reference the left, upper and diagonal samples.</summary>
    /// <param name="predictor">The prediction rule.</param>
    /// <param name="expected">The prediction for the neighbours.</param>
    /// <returns>A task that completes after the prediction is checked.</returns>
    [Test]
    [Arguments(1, Left)]
    [Arguments(Above, Up)]
    [Arguments(AboveLeft, Diagonal)]
    [Arguments(HalfVertical, Left + ((Up - Diagonal) >> 1))]
    public async Task Predict_Rule_UsesNeighbours(int predictor, int expected)
    {
        ReadOnlySpan<ushort> plane = [Diagonal, Up, Left, 0];
        var scan = new JpegLosslessScan(predictor, 0, InitialPrediction);
        await Assert.That(scan.Predict(plane, Index, Stride, false, false)).IsEqualTo(expected);
    }

    /// <summary>Builds one malformed lossless stream.</summary>
    /// <param name="scenario">The layout.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] Build(JpegLosslessScenario scenario)
    {
        var scan = JpegTestStream.Scan(1, 0, 0, JpegTestStream.Selector(JpegTestStream.FirstComponent, 0));
        var row = JpegTestStream.Entropy("00000000");
        var table = JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0);
        var gray = JpegTestStream.GrayFrame(JpegMarker.StartOfFrame3, Row, 1);
        return scenario switch
        {
            JpegLosslessScenario.MissingEnd => JpegTestStream.Join(JpegTestStream.Start(), gray, table, scan, row),
            JpegLosslessScenario.ExtraStart => JpegTestStream.Join(JpegTestStream.Start(), gray, table, scan, row, JpegTestStream.Start(), JpegTestStream.End()),
            JpegLosslessScenario.ExtraFrame => JpegTestStream.Join(JpegTestStream.Start(), gray, table, scan, row, gray, JpegTestStream.End()),
            JpegLosslessScenario.IncompleteComponents => JpegTestStream.Join(
                JpegTestStream.Start(),
                JpegTestStream.ColorFrame(JpegMarker.StartOfFrame3, Row, 1, JpegTestStream.NoSampling),
                table,
                scan,
                row,
                JpegTestStream.End()),
            JpegLosslessScenario.TooManySamples => JpegTestStream.Join(
                JpegTestStream.Start(),
                JpegTestStream.ColorFrame(JpegMarker.StartOfFrame3, Row, Row, DenseSampling),
                table,
                JpegTestStream.Scan(
                    1,
                    0,
                    0,
                    JpegTestStream.Selector(JpegTestStream.FirstComponent, 0),
                    JpegTestStream.Selector(JpegTestStream.SecondComponent, 0),
                    JpegTestStream.Selector(JpegTestStream.ThirdComponent, 0)),
                row,
                JpegTestStream.End()),
            JpegLosslessScenario.PartialRowRestart => JpegTestStream.Join(JpegTestStream.Start(), gray, table, JpegTestStream.RestartInterval(PartialRow), scan, row, JpegTestStream.End()),
            _ => JpegTestStream.Join(
                JpegTestStream.Start(),
                JpegTestStream.GrayFrame(JpegMarker.StartOfFrame3, 1, 1),
                JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, LargestCategory),
                scan,
                JpegTestStream.Entropy($"0{LargestMagnitude}"),
                JpegTestStream.End()),
        };
    }
}
