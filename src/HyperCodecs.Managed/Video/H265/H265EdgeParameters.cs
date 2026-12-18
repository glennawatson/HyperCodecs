// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The settings that decide how an edge segment is filtered.</summary>
/// <param name="Strength">The boundary filtering strength.</param>
/// <param name="QuantiserAverage">The rounded average of the quantisers of the two sides, plus any chroma offset.</param>
/// <param name="ClippingThresholdOffsetDividedBy2">Half the clipping threshold offset of the slice that holds the Q side.</param>
/// <param name="BetaOffsetDividedBy2">Half the strength threshold offset of the slice that holds the Q side.</param>
/// <param name="BitDepth">The bit depth of the colour component.</param>
/// <param name="KeepPreceding">Whether the samples on the P side must be left as they are.</param>
/// <param name="KeepFollowing">Whether the samples on the Q side must be left as they are.</param>
internal readonly record struct H265EdgeParameters(
    int Strength,
    int QuantiserAverage,
    int ClippingThresholdOffsetDividedBy2,
    int BetaOffsetDividedBy2,
    int BitDepth,
    bool KeepPreceding,
    bool KeepFollowing);
