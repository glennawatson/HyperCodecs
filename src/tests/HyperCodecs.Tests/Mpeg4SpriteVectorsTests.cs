// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4SpriteVectors"/>.</summary>
public sealed class Mpeg4SpriteVectorsTests
{
    /// <summary>The luminance offset of the translation, in warp steps.</summary>
    private const int Offset = 8;

    /// <summary>The factor between quarter and half sample vectors.</summary>
    private const int Doubling = 2;

    /// <summary>The quarter sample accuracy code.</summary>
    private const int QuarterAccuracy = 1;

    /// <summary>The motion vector range code of the tests.</summary>
    private const int RangeCode = 1;

    /// <summary>A translation that no vector can hold.</summary>
    private const int HugeOffset = 1 << 20;

    /// <summary>Checks that quarter sample vectors are twice the half sample vectors of the same translation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compute_Translation_DoublesForQuarterSampleVectors()
    {
        var sprite = new Mpeg4SpriteParameters(1, QuarterAccuracy, 0, 0, Offset, Offset, 0, 0, 0, 0, 0, 0);

        var half = Mpeg4SpriteVectors.Compute(sprite, 0, 0, RangeCode, false);
        var quarter = Mpeg4SpriteVectors.Compute(sprite, 0, 0, RangeCode, true);

        await Assert.That(quarter.X).IsEqualTo(half.X * Doubling);
        await Assert.That(quarter.Y).IsEqualTo(half.Y * Doubling);
    }

    /// <summary>Checks that a translation beyond the range of the vector codes is limited.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compute_HugeTranslation_IsLimitedToTheRange()
    {
        var sprite = new Mpeg4SpriteParameters(1, QuarterAccuracy, 0, 0, HugeOffset, -HugeOffset, 0, 0, 0, 0, 0, 0);

        var vector = Mpeg4SpriteVectors.Compute(sprite, 0, 0, RangeCode, false);

        await Assert.That(vector.X).IsGreaterThan(0);
        await Assert.That(vector.Y).IsLessThan(0);
        await Assert.That(vector.X).IsLessThan(HugeOffset);
    }
}
