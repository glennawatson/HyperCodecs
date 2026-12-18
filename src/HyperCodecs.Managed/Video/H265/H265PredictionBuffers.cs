// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The work areas of inter prediction: the 14 bit intermediate predictions of each list and the rows the separable interpolation passes between its two stages.</summary>
internal sealed class H265PredictionBuffers
{
    /// <summary>The largest prediction block side.</summary>
    private const int MaximumSide = 64;

    /// <summary>The extra rows the vertical filter needs above and below a block.</summary>
    private const int FilterExtra = 7;

    /// <summary>Initializes a new instance of the <see cref="H265PredictionBuffers"/> class.</summary>
    internal H265PredictionBuffers()
    {
        List0 = new short[MaximumSide * MaximumSide];
        List1 = new short[MaximumSide * MaximumSide];
        Horizontal = new short[(MaximumSide + FilterExtra) * MaximumSide];
        Reference = new ushort[(MaximumSide + FilterExtra) * (MaximumSide + FilterExtra)];
    }

    /// <summary>Gets the block of reference samples and the margins the filter reads around it, row after row.</summary>
    internal ushort[] Reference { get; }

    /// <summary>Gets the list 0 prediction, row after row.</summary>
    internal short[] List0 { get; }

    /// <summary>Gets the list 1 prediction, row after row.</summary>
    internal short[] List1 { get; }

    /// <summary>Gets the rows filtered horizontally, before the vertical filter.</summary>
    internal short[] Horizontal { get; }
}
