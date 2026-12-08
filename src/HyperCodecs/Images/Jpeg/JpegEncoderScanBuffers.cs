// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Holds the encoding workspace and quantisation factors for a JPEG scan.</summary>
/// <param name="samples">The centered samples of each full-resolution block.</param>
/// <param name="chroma">The two reduced chroma blocks.</param>
/// <param name="coefficients">The quantised coefficients of one block.</param>
/// <param name="predictors">The average history for each component.</param>
/// <param name="factors">The reciprocal quantisation steps in coefficient order.</param>
internal readonly ref struct JpegEncoderScanBuffers(
    Span<float> samples,
    Span<float> chroma,
    Span<int> coefficients,
    Span<int> predictors,
    ReadOnlySpan<float> factors)
{
    /// <summary>Gets the full-resolution sample blocks.</summary>
    internal Span<float> Samples { get; } = samples;

    /// <summary>Gets the reduced chroma blocks.</summary>
    internal Span<float> Chroma { get; } = chroma;

    /// <summary>Gets the quantised coefficients of one block.</summary>
    internal Span<int> Coefficients { get; } = coefficients;

    /// <summary>Gets the preceding average coefficient for each component.</summary>
    internal Span<int> Predictors { get; } = predictors;

    /// <summary>Gets the reciprocal quantisation steps in coefficient order.</summary>
    internal ReadOnlySpan<float> Factors { get; } = factors;
}
