// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests the frame dual-prime prediction of MPEG-2 P-pictures.</summary>
public sealed class MpegVideoPredictionDualPrimeTests
{
    /// <summary>The side of the test frame, three macroblocks across and down.</summary>
    private const int Side = 48;

    /// <summary>The macroblock side.</summary>
    private const int MacroblockSide = 16;

    /// <summary>The centre macroblock of the frame, whose neighbours are all inside the picture.</summary>
    private const int CentreAddress = 4;

    /// <summary>The flat reference sample.</summary>
    private const byte Sample = 100;

    /// <summary>The first bit is a zero horizontal vector, then a zero differential, twice: 1 0 1 0.</summary>
    private const byte ZeroDualPrime = 0xA0;

    /// <summary>Checks that a flat reference predicts a flat macroblock through both field pairs.</summary>
    /// <param name="topFirst">Whether the top field is displayed first.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Write_DualPrimeOverAFlatReference_PredictsTheFlatSample(bool topFirst) =>
        await Assert.That(PredictCentre(topFirst)).IsTrue();

    /// <summary>Reads a zero dual-prime vector and predicts the centre macroblock.</summary>
    /// <param name="topFirst">Whether the top field is displayed first.</param>
    /// <returns>Whether every luma sample of the macroblock equals the flat reference.</returns>
    private static bool PredictCentre(bool topFirst)
    {
        var reference = new VideoFrame(Side, Side, 0);
        reference.Y.AsSpan().Fill(Sample);
        reference.U.AsSpan().Fill(Sample);
        reference.V.AsSpan().Fill(Sample);
        var frame = new VideoFrame(Side, Side, 0);
        var sequence = new MpegVideoSequence(Side, Side, 1, true, true, false, MpegVideoEncodeRate.FromCode(MpegVideoFrameRate.FramesPerSecond25));
        var code = new MpegVideoVectorCode(1, 1, false);
        var header = new MpegVideoPictureHeader(MpegVideoPictureType.Predictive, 0, code, code);
        var picture = MpegVideoPictureCoding.Frame with { TopFieldFirst = topFirst };
        var plan = new MpegVideoSlicePlan(sequence, header, picture, new(reference, null, null));
        var bits = new MostSignificantBitReader([ZeroDualPrime]);
        var state = default(MpegVideoMotionState);
        state.Read(ref bits, MpegVideoMacroblockMode.Forward, plan, MpegVideoMotionMode.DualPrime);
        MpegVideoPrediction.Write(frame, CentreAddress, plan, ref state);
        for (var row = MacroblockSide; row < MacroblockSide + MacroblockSide; row++)
        {
            for (var column = MacroblockSide; column < MacroblockSide + MacroblockSide; column++)
            {
                if (frame.Y[(row * Side) + column] != Sample)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
