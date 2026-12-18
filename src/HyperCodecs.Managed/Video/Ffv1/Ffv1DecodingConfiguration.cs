// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Validated parameters shared by the FFV1 v3 packets of a track.</summary>
/// <param name="Grid">The slice grid.</param>
/// <param name="Chroma">Whether Cb and Cr are coded.</param>
/// <param name="HorizontalShift">The horizontal chroma subsampling exponent.</param>
/// <param name="VerticalShift">The vertical chroma subsampling exponent.</param>
/// <param name="BitsPerSample">The precision of the coded samples.</param>
/// <param name="SliceParity">Whether each slice carries a CRC and error status.</param>
/// <param name="Intra">Whether all pictures must be keyframes.</param>
/// <param name="Rice">Whether slice samples use Golomb-Rice instead of range coding.</param>
/// <param name="CustomTransitions">Custom probability transitions, or null for the default.</param>
/// <param name="Quantizers">The quantization sets, indexed by each slice header.</param>
internal sealed record Ffv1DecodingConfiguration(
    Ffv1SliceGrid Grid,
    bool Chroma,
    int HorizontalShift,
    int VerticalShift,
    int BitsPerSample,
    bool SliceParity,
    bool Intra,
    bool Rice,
    ushort[]? CustomTransitions,
    Ffv1QuantizationSet[] Quantizers)
{
    /// <summary>Gets the probability transitions used to decode slice headers and samples.</summary>
    internal ReadOnlySpan<ushort> Transitions => CustomTransitions is { } custom ? custom : Ffv1RangeStates.DefaultPairs;
}
