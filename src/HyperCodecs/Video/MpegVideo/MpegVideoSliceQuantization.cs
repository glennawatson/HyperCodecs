// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The active quantizer and DC predictor storage of one slice.</summary>
/// <param name="weights">The active luma and chroma quantizer weights.</param>
/// <param name="predictors">The DC predictor storage of the three components.</param>
/// <param name="scale">The initial quantizer scale.</param>
internal readonly ref struct MpegVideoSliceQuantization(ReadOnlySpan<byte> weights, Span<int> predictors, int scale)
{
    /// <summary>Gets the current luma and chroma quantizer weights.</summary>
    internal ReadOnlySpan<byte> Weights { get; } = weights;

    /// <summary>Gets the DC predictors of the three components.</summary>
    internal Span<int> Predictors { get; } = predictors;

    /// <summary>Gets the active quantizer scale.</summary>
    internal int Scale { get; } = scale;
}
