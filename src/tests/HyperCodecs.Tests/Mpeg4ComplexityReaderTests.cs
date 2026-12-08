// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4ComplexityReader"/> through the layer header.</summary>
public sealed class Mpeg4ComplexityReaderTests
{
    /// <summary>The bits of the estimation method.</summary>
    private const int MethodBits = 2;

    /// <summary>The estimation method that adds the second version flags.</summary>
    private const int VersionTwoMethod = 1;

    /// <summary>An estimation method that is not defined.</summary>
    private const int InvalidMethod = 2;

    /// <summary>The flags of the shape group.</summary>
    private const int ShapeFlags = 6;

    /// <summary>The flags of the first texture group.</summary>
    private const int TextureFlags = 4;

    /// <summary>The flags of the coefficient group.</summary>
    private const int CoefficientFlags = 4;

    /// <summary>The flags of the motion group.</summary>
    private const int MotionFlags = 6;

    /// <summary>The flags of the second version group.</summary>
    private const int VersionTwoFlags = 2;

    /// <summary>The intra bits when every flag of every group is set.</summary>
    private const int FullIntraBits = 100;

    /// <summary>The predicted bits when every flag of every group is set.</summary>
    private const int FullPredictedBits = 64;

    /// <summary>The bidirectional bits when every flag of every group is set.</summary>
    private const int FullBidirectionalBits = 8;

    /// <summary>Checks that a layer with every estimate set totals the bits of every picture header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_EveryEstimate_TotalsThePictureHeaderBits()
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { Complexity = Estimation(VersionTwoMethod, true, true, true, true, true) }.ToBytes());

        await Assert.That(Required.Value(layer).Complexity.Intra).IsEqualTo(FullIntraBits);
        await Assert.That(layer.Complexity.Predicted).IsEqualTo(FullPredictedBits);
        await Assert.That(layer.Complexity.Bidirectional).IsEqualTo(FullBidirectionalBits);
    }

    /// <summary>Checks that groups that are left out add no bits, and that the second version group is only read by method 1.</summary>
    /// <param name="method">The estimation method.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(VersionTwoMethod)]
    public async Task Find_NoEstimates_AddsNoBits(int method)
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer { Complexity = Estimation(method, false, false, false, false, false) }.ToBytes());

        await Assert.That(Required.Value(layer).Complexity).IsEqualTo(default(Mpeg4ComplexityBits));
        await Assert.That(layer.Width).IsEqualTo(new Mpeg4TestLayer().Width);
    }

    /// <summary>Checks that a layer with estimation disabled adds no bits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_EstimationDisabled_AddsNoBits()
    {
        var layer = Mpeg4LayerFinder.Find(new Mpeg4TestLayer().ToBytes());

        await Assert.That(Required.Value(layer).Complexity).IsEqualTo(default(Mpeg4ComplexityBits));
    }

    /// <summary>Checks that an undefined estimation method is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_InvalidMethod_ThrowsInvalidData()
    {
        var layer = new Mpeg4TestLayer { Complexity = Estimation(InvalidMethod, false, false, false, false, false) };

        await Assert.That(() => Mpeg4LayerFinder.Find(layer.ToBytes())).Throws<InvalidDataException>();
    }

    /// <summary>Writes the complexity estimation header after its disable flag.</summary>
    /// <param name="method">The estimation method.</param>
    /// <param name="shape">Whether the shape group has every flag set.</param>
    /// <param name="texture">Whether the first texture group has every flag set.</param>
    /// <param name="coefficients">Whether the coefficient group has every flag set.</param>
    /// <param name="motion">Whether the motion group has every flag set.</param>
    /// <param name="versionTwo">Whether the second version group has every flag set.</param>
    /// <returns>The bits.</returns>
    private static Mpeg4TestBits Estimation(int method, bool shape, bool texture, bool coefficients, bool motion, bool versionTwo)
    {
        var bits = new Mpeg4TestBits();
        bits.Write(method, MethodBits);
        Group(bits, shape, ShapeFlags);
        Group(bits, texture, TextureFlags);
        bits.Marker();
        Group(bits, coefficients, CoefficientFlags);
        Group(bits, motion, MotionFlags);
        bits.Marker();
        if (method == VersionTwoMethod)
        {
            Group(bits, versionTwo, VersionTwoFlags);
        }

        return bits;
    }

    /// <summary>Writes a group of estimate flags: a one when the group is left out, otherwise a zero and the flags.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="present">Whether the group is present, with every flag set.</param>
    /// <param name="flags">The number of flags.</param>
    private static void Group(Mpeg4TestBits bits, bool present, int flags)
    {
        bits.Flag(!present);
        for (var index = 0; present && index < flags; index++)
        {
            bits.Flag(true);
        }
    }
}
