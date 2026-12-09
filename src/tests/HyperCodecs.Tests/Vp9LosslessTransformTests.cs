// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Checks that the scalar and vector column transforms of the VP9 lossless transform agree.</summary>
public sealed class Vp9LosslessTransformTests
{
    /// <summary>The number of residuals in a 4 by 4 block.</summary>
    private const int Count = 16;

    /// <summary>The step between the generated residuals.</summary>
    private const int Step = 37;

    /// <summary>The offset that makes some residuals negative.</summary>
    private const int Offset = 300;

    /// <summary>Checks that the scalar path gives the same columns as the vector path.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformColumns_ScalarAndVector_Agree()
    {
        var scalar = new int[Count];
        var vector = new int[Count];
        for (var index = 0; index < Count; index++)
        {
            scalar[index] = (index * Step) - Offset;
            vector[index] = scalar[index];
        }

        Vp9LosslessTransform.TransformColumns(scalar, vector: false);
        Vp9LosslessTransform.TransformColumns(vector, vector: true);
        await Assert.That(scalar.SequenceEqual(vector)).IsTrue();
    }
}
