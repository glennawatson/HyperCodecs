// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>What the deblocking filter needs to know about a slice.</summary>
/// <param name="DisableDeblockingFilterIndicator">What the filter does at the slice's edges: 0 filters, 1 not at all, 2 not across slice edges.</param>
/// <param name="AlphaOffset">The offset of the filter strength, in quantiser steps.</param>
/// <param name="BetaOffset">The offset of the filter threshold, in quantiser steps.</param>
/// <param name="ChromaOffset">The offset of the quantiser of the first chroma plane from the luma quantiser.</param>
/// <param name="SecondChromaOffset">The offset of the quantiser of the second chroma plane from the luma quantiser.</param>
/// <param name="IsSwitching">Whether the slice is an SP or SI slice, whose macroblocks the filter treats as intra.</param>
internal readonly record struct H264FullSliceInfo(
    int DisableDeblockingFilterIndicator,
    int AlphaOffset,
    int BetaOffset,
    int ChromaOffset,
    int SecondChromaOffset,
    bool IsSwitching);
