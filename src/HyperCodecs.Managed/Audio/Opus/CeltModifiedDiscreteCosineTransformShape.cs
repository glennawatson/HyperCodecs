// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>The window an inverse MDCT blends the ends of its block with, and how long the transform is.</summary>
internal readonly ref struct CeltModifiedDiscreteCosineTransformShape
{
    /// <summary>Initializes a new instance of the <see cref="CeltModifiedDiscreteCosineTransformShape"/> struct.</summary>
    /// <param name="window">The rising half of the power-complementary window.</param>
    /// <param name="overlap">The samples the window blends over.</param>
    /// <param name="shift">How many times the longest transform is halved.</param>
    internal CeltModifiedDiscreteCosineTransformShape(ReadOnlySpan<float> window, int overlap, int shift)
    {
        Window = window;
        Overlap = overlap;
        Shift = shift;
    }

    /// <summary>Gets the rising half of the power-complementary window.</summary>
    internal ReadOnlySpan<float> Window { get; }

    /// <summary>Gets the samples the window blends over.</summary>
    internal int Overlap { get; }

    /// <summary>Gets how many times the longest transform is halved.</summary>
    internal int Shift { get; }
}
