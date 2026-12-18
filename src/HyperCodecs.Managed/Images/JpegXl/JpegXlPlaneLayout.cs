// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The locations and prediction parameters used to decode a Modular channel.</summary>
/// <param name="channel">The channel order in the group.</param>
/// <param name="sampleCount">The sample slots before the predictor workspace.</param>
/// <param name="channels">The encoded channel descriptors.</param>
/// <param name="weightParameters">The weighted predictor's coefficients.</param>
internal readonly ref struct JpegXlPlaneLayout(
    int channel,
    int sampleCount,
    ReadOnlySpan<JpegXlChannel> channels,
    ReadOnlySpan<byte> weightParameters)
{
    /// <summary>Gets the current channel index.</summary>
    internal int Channel { get; } = channel;

    /// <summary>Gets the number of sample slots before the predictor workspace.</summary>
    internal int SampleCount { get; } = sampleCount;

    /// <summary>Gets the encoded channel descriptors.</summary>
    internal ReadOnlySpan<JpegXlChannel> Channels { get; } = channels;

    /// <summary>Gets the weighted predictor's coefficients.</summary>
    internal ReadOnlySpan<byte> WeightParameters { get; } = weightParameters;
}
