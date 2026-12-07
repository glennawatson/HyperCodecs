// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.OpenExr;

/// <summary>Borrows one packed source representation for OpenEXR encoding.</summary>
/// <param name="rgba8">Straight linear byte samples, or an empty span for FLOAT input.</param>
/// <param name="rgbaFloat">Associated linear float samples, or an empty span for RGBA8 input.</param>
internal readonly ref struct OpenExrEncoderInput(ReadOnlySpan<byte> rgba8, ReadOnlySpan<float> rgbaFloat)
{
    /// <summary>The packed RGBA8 samples, if supplied.</summary>
    private readonly ReadOnlySpan<byte> _rgba8 = rgba8;

    /// <summary>The packed FLOAT samples, if supplied.</summary>
    private readonly ReadOnlySpan<float> _rgbaFloat = rgbaFloat;

    /// <summary>Packs one row into OpenEXR's alphabetical channel planes.</summary>
    /// <param name="start">The index of the first input channel sample.</param>
    /// <param name="sampleCount">The number of input channel samples in the row.</param>
    /// <param name="destination">The reserved scanline payload.</param>
    internal void WriteRow(int start, int sampleCount, Span<byte> destination)
    {
        if (_rgbaFloat.IsEmpty)
        {
            OpenExrEncoderSamples.WriteBytes(_rgba8.Slice(start, sampleCount), destination);
        }
        else
        {
            OpenExrEncoderSamples.WriteFloats(_rgbaFloat.Slice(start, sampleCount), destination);
        }
    }
}
