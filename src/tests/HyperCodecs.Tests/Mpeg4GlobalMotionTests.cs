// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests the translation of <see cref="Mpeg4GlobalMotion"/>, which sprite pictures with one warping point use.</summary>
public sealed class Mpeg4GlobalMotionTests
{
    /// <summary>The width and height of the pictures.</summary>
    private const int Side = 32;

    /// <summary>The width and height of the chrominance planes.</summary>
    private const int ChromaSide = Side / 2;

    /// <summary>The number of warping points of the warp that is applied sample by sample.</summary>
    private const int TwoPointWarp = 2;

    /// <summary>The number of fractional bits of a general warp.</summary>
    private const int GeneralShift = 16;

    /// <summary>The number of vector steps in a sample at quarter sample accuracy.</summary>
    private const int QuarterSteps = 4;

    /// <summary>The half sample accuracy code.</summary>
    private const int HalfAccuracy = 0;

    /// <summary>The quarter sample accuracy code.</summary>
    private const int QuarterAccuracy = 1;

    /// <summary>The number of fraction bits of a quarter sample step of the half sample translation.</summary>
    private const int HalfSampleStep = 1;

    /// <summary>A translation of two whole samples at half sample accuracy.</summary>
    private const int TwoSamples = 4;

    /// <summary>The number of samples that a translation of <see cref="TwoSamples"/> moves.</summary>
    private const int ShiftedSamples = 2;

    /// <summary>A translation far outside the picture.</summary>
    private const int FarAway = 4000;

    /// <summary>The horizontal weight of a sample in the quarter sample interpolation, in sixteenths.</summary>
    private const int QuarterWeight = 4;

    /// <summary>The weights of the interpolation add up to this.</summary>
    private const int SixteenthSteps = 16;

    /// <summary>The rounding offset of the interpolation of a translation.</summary>
    private const int Rounder = 128;

    /// <summary>The number of bits that the interpolation shifts out.</summary>
    private const int InterpolationShift = 8;

    /// <summary>The factor of a row in the test pattern.</summary>
    private const int RowFactor = 7;

    /// <summary>The factor of a column in the test pattern.</summary>
    private const int ColumnFactor = 3;

    /// <summary>The macroblock that is predicted, which has room to its right and below.</summary>
    private const int Column = 0;

    /// <summary>The sample inspected, which is well inside the macroblock.</summary>
    private const int Probe = 5;

    /// <summary>The index of the inspected luminance sample.</summary>
    private const int ProbeIndex = (Probe * Side) + Probe;

    /// <summary>The index of the inspected chrominance sample.</summary>
    private const int ChromaProbeIndex = (Probe * ChromaSide) + Probe;

    /// <summary>Checks that no translation reproduces the reference.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_NoTranslation_CopiesTheReference()
    {
        var reference = Pattern();
        var target = new VideoFrame(Side, Side, 0);

        Predict(reference, target, new(1, HalfAccuracy, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), false);

        await Assert.That(target.Y[ProbeIndex]).IsEqualTo(reference.Y[ProbeIndex]);
        await Assert.That(target.U[ChromaProbeIndex]).IsEqualTo(reference.U[ChromaProbeIndex]);
        await Assert.That(target.V[ChromaProbeIndex]).IsEqualTo(reference.V[ChromaProbeIndex]);
    }

    /// <summary>Checks that a whole sample translation moves the reference.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_WholeSampleTranslation_MovesTheReference()
    {
        var reference = Pattern();
        var target = new VideoFrame(Side, Side, 0);

        Predict(reference, target, new(1, HalfAccuracy, 0, 0, TwoSamples, 0, 0, 0, 0, 0, 0, 0), false);

        await Assert.That(target.Y[ProbeIndex]).IsEqualTo(reference.Y[ProbeIndex + ShiftedSamples]);
    }

    /// <summary>Checks that a half sample translation averages two samples, rounding according to the rounding control.</summary>
    /// <param name="roundingDown">Whether half samples round down.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Predict_HalfSampleTranslation_AveragesTwoSamples(bool roundingDown)
    {
        var reference = Pattern();
        var target = new VideoFrame(Side, Side, 0);

        Predict(reference, target, new(1, HalfAccuracy, 0, 0, HalfSampleStep, 0, 0, 0, 0, 0, 0, 0), roundingDown);

        var sum = reference.Y[ProbeIndex] + reference.Y[ProbeIndex + 1] + (roundingDown ? 0 : 1);
        await Assert.That(target.Y[ProbeIndex]).IsEqualTo((byte)(sum >> 1));
    }

    /// <summary>Checks that a quarter sample translation interpolates between two samples.</summary>
    /// <param name="roundingDown">Whether half samples round down.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Predict_QuarterSampleTranslation_Interpolates(bool roundingDown)
    {
        var reference = Pattern();
        var target = new VideoFrame(Side, Side, 0);

        Predict(reference, target, new(1, QuarterAccuracy, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0), roundingDown);

        var weighted = (reference.Y[ProbeIndex] * (SixteenthSteps - QuarterWeight)) + (reference.Y[ProbeIndex + 1] * QuarterWeight);
        var expected = ((weighted * SixteenthSteps) + Rounder - (roundingDown ? 1 : 0)) >> InterpolationShift;
        await Assert.That(target.Y[ProbeIndex]).IsEqualTo((byte)expected);
    }

    /// <summary>Checks that translations far outside the picture repeat the edge samples.</summary>
    /// <param name="offset">The translation in both directions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FarAway)]
    [Arguments(-FarAway)]
    public async Task Predict_TranslationOutsideThePicture_RepeatsTheEdge(int offset)
    {
        var reference = Pattern();
        var target = new VideoFrame(Side, Side, 0);

        Predict(reference, target, new(1, HalfAccuracy, 0, 0, offset, offset, offset, offset, 0, 0, 0, 0), false);

        var corner = offset > 0 ? (Side * Side) - 1 : 0;
        await Assert.That(target.Y[ProbeIndex]).IsEqualTo(reference.Y[corner]);
    }

    /// <summary>Checks that a warp with more than one point is applied sample by sample.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_WarpWithManyPoints_WarpsSampleBySample()
    {
        var reference = Pattern();
        var target = new VideoFrame(Side, Side, 0);
        var sprite = new Mpeg4SpriteParameters(TwoPointWarp, QuarterAccuracy, GeneralShift, GeneralShift, 0, 0, 0, 0, QuarterSteps << GeneralShift, 0, 0, QuarterSteps << GeneralShift);
        var motion = new Mpeg4GlobalMotion();
        motion.Configure(sprite, Side, Side, false);

        motion.Predict(reference, target, Column, 0);

        await Assert.That(target.Y[ProbeIndex]).IsEqualTo(reference.Y[ProbeIndex]);
    }

    /// <summary>Predicts the top left macroblock with a translation.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture to fill.</param>
    /// <param name="sprite">The warp.</param>
    /// <param name="roundingDown">Whether half samples round down.</param>
    private static void Predict(VideoFrame reference, VideoFrame target, in Mpeg4SpriteParameters sprite, bool roundingDown)
    {
        var motion = new Mpeg4GlobalMotion();
        motion.Configure(sprite, Side, Side, roundingDown);
        motion.Predict(reference, target, Column, 0);
    }

    /// <summary>Makes a picture whose samples differ from their neighbours.</summary>
    /// <returns>The picture.</returns>
    private static VideoFrame Pattern()
    {
        var frame = new VideoFrame(Side, Side, 0);
        for (var index = 0; index < frame.Y.Length; index++)
        {
            frame.Y[index] = (byte)(((index / Side) * RowFactor) + ((index % Side) * ColumnFactor));
        }

        for (var index = 0; index < frame.U.Length; index++)
        {
            frame.U[index] = (byte)(((index / ChromaSide) * RowFactor) + ((index % ChromaSide) * ColumnFactor));
            frame.V[index] = (byte)(frame.U[index] + 1);
        }

        return frame;
    }
}
