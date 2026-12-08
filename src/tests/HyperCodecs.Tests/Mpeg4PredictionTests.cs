// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4Prediction"/>.</summary>
public sealed class Mpeg4PredictionTests
{
    /// <summary>The width and height of the pictures.</summary>
    private const int Side = 32;

    /// <summary>The width and height of the chrominance planes.</summary>
    private const int ChromaSide = Side / 2;

    /// <summary>The luminance side of a macroblock.</summary>
    private const int MacroblockSide = 16;

    /// <summary>The index of the last chrominance sample.</summary>
    private const int ChromaCorner = (ChromaSide * ChromaSide) - 1;

    /// <summary>The width of a chrominance block.</summary>
    private const int BlockSide = 8;

    /// <summary>The factor of a row in the test pattern.</summary>
    private const int RowFactor = 7;

    /// <summary>The factor of a column in the test pattern.</summary>
    private const int ColumnFactor = 3;

    /// <summary>A vector that points far past the bottom right of the picture.</summary>
    private const int FarAway = 4000;

    /// <summary>The macroblock column and row of the last macroblock.</summary>
    private const int LastMacroblock = 1;

    /// <summary>Checks that four vectors that point past the bottom right corner repeat the corner sample in the chrominance.</summary>
    /// <param name="quarterPixel">Whether vectors have quarter sample precision.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PredictFourVectors_VectorsPastTheCorner_RepeatTheCornerSample(bool quarterPixel)
    {
        var reference = Pattern();
        var target = new VideoFrame(Side, Side, 0);
        var prediction = new Mpeg4Prediction();
        prediction.Configure(quarterPixel, Side, Side);
        Mpeg4Vector[] vectors = [new(FarAway, FarAway), new(FarAway, FarAway), new(FarAway, FarAway), new(FarAway, FarAway)];

        prediction.PredictFourVectors(reference, target, LastMacroblock, LastMacroblock, vectors, Mpeg4Averaging.Put);

        await Assert.That(target.U[ChromaCorner]).IsEqualTo(reference.U[ChromaCorner]);
        await Assert.That(target.V[ChromaCorner]).IsEqualTo(reference.V[ChromaCorner]);
        await Assert.That(target.Y[(Side * Side) - 1]).IsEqualTo(reference.Y[(Side * Side) - 1]);
    }

    /// <summary>Checks that predicting both fields of a macroblock from the same parity fields with no motion reproduces the reference.</summary>
    /// <param name="quarterPixel">Whether vectors have quarter sample precision.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PredictFields_NoMotion_ReproducesTheReference(bool quarterPixel)
    {
        var reference = Pattern();
        var target = new VideoFrame(Side, Side, 0);
        var prediction = new Mpeg4Prediction();
        prediction.Configure(quarterPixel, Side, Side);
        Mpeg4Vector[] vectors = [default, default];
        byte[] sources = [0, 1];

        prediction.PredictFields(reference, target, 0, 0, vectors, sources, Mpeg4Averaging.Put);

        for (var y = 0; y < MacroblockSide; y++)
        {
            await Assert.That(target.Y.AsSpan(y * Side, MacroblockSide).SequenceEqual(reference.Y.AsSpan(y * Side, MacroblockSide))).IsTrue();
        }

        await Assert.That(target.U.AsSpan(0, BlockSide).SequenceEqual(reference.U.AsSpan(0, BlockSide))).IsTrue();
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
