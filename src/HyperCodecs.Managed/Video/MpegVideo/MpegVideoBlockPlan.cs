// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The transform coding parameters for one block.</summary>
/// <param name="weights">The sixty-four inverse quantizer weights.</param>
/// <param name="scale">The quantizer scale of the current macroblock.</param>
/// <param name="coding">The picture's precision, scan and table settings.</param>
/// <param name="mpeg2">Whether H.262 escape and mismatch control apply.</param>
/// <param name="hasOnlyConstantCoefficient">Whether the block contains only its constant coefficient.</param>
internal readonly ref struct MpegVideoBlockPlan(ReadOnlySpan<byte> weights, int scale, MpegVideoPictureCoding coding, bool mpeg2, bool hasOnlyConstantCoefficient)
{
    /// <summary>Gets the inverse quantizer weights in transform order.</summary>
    internal ReadOnlySpan<byte> Matrix { get; } = weights;

    /// <summary>Gets the effective macroblock scale.</summary>
    internal int QuantizerScale { get; } = scale;

    /// <summary>Gets the active picture coding.</summary>
    internal MpegVideoPictureCoding Picture { get; } = coding;

    /// <summary>Gets whether to use the MPEG-2 reconstruction rules.</summary>
    internal bool UsesMpeg2 { get; } = mpeg2;

    /// <summary>Gets whether the block ends immediately after its constant coefficient.</summary>
    internal bool HasOnlyConstantCoefficient { get; } = hasOnlyConstantCoefficient;
}
