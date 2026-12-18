// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The neighbouring samples an intra predicted block predicts from.</summary>
internal sealed class H264FullEdge
{
    /// <summary>The most samples an edge holds on one side: twice the width of the largest block that uses the top right samples.</summary>
    internal const int MaximumSamples = 32;

    /// <summary>Gets the samples above the block, followed by the samples above and to the right.</summary>
    internal int[] Top { get; } = new int[MaximumSamples];

    /// <summary>Gets the samples to the left of the block.</summary>
    internal int[] Left { get; } = new int[MaximumSamples];

    /// <summary>Gets the room the filter of 8x8 blocks keeps the smoothed samples above the block in.</summary>
    internal int[] TopSmoothed { get; } = new int[MaximumSamples];

    /// <summary>Gets the room the filter of 8x8 blocks keeps the smoothed samples to the left of the block in.</summary>
    internal int[] LeftSmoothed { get; } = new int[MaximumSamples];

    /// <summary>Gets or sets the sample above and to the left of the block.</summary>
    internal int Corner { get; set; }

    /// <summary>Gets or sets a value indicating whether the samples above the block are all available.</summary>
    internal bool HasTop { get; set; }

    /// <summary>Gets or sets a value indicating whether the samples above and to the right of the block are all available.</summary>
    internal bool HasTopRight { get; set; }

    /// <summary>Gets or sets a value indicating whether the samples to the left of the block are all available.</summary>
    internal bool HasLeft { get; set; }

    /// <summary>Gets or sets a value indicating whether the sample above and to the left of the block is available.</summary>
    internal bool HasCorner { get; set; }
}
