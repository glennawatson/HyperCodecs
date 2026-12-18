// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Video.H263;

/// <summary>Controls the H.263 picture headers and optional coding modes.</summary>
/// <param name="MotionMode">The header layout and motion vector rules.</param>
/// <param name="Clock">The picture clock, or default for the standard clock.</param>
/// <param name="SampleAspectRatio">The sample aspect ratio, or default for the picture format's usual ratio.</param>
/// <param name="UseModifiedQuantization">Whether to signal Annex T quantizers and level ranges.</param>
/// <param name="IntraPrediction">The Annex I coefficient predictor for intra macroblocks, or disabled for baseline coding.</param>
[DebuggerDisplay("{MotionMode}, intra prediction {IntraPrediction}, modified quantization {UseModifiedQuantization}")]
public readonly record struct H263EncoderOptions(
    H263MotionMode MotionMode,
    H263PictureClock Clock,
    VideoSampleAspectRatio SampleAspectRatio,
    bool UseModifiedQuantization,
    H263IntraPrediction IntraPrediction)
{
    /// <summary>Gets whether the encoder can use Annex S inter coefficient and block pattern codes. Requires an extended motion mode.</summary>
    public bool UseAlternativeInterCodes { get; init; }

    /// <summary>Gets the Annex F prediction mode for inter pictures.</summary>
    public H263AdvancedPredictionMode AdvancedPrediction { get; init; }

    /// <summary>Gets whether to apply Annex J deblocking inside the coding loop. Requires an extended motion mode.</summary>
    public bool UseDeblockingFilter { get; init; }

    /// <summary>Gets the Annex K slice layout. The default uses ordinary macroblock groups.</summary>
    public H263SliceOptions Slices { get; init; }
}
