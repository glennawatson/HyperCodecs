// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video;

/// <summary>The dimensions, sample layout, and timing shared by every frame in a YUV4MPEG2 stream.</summary>
/// <param name="Width">The frame width in luma samples, a multiple of the horizontal sampling factor.</param>
/// <param name="Height">The frame height in luma samples. With interlacing, each field must also fit the vertical sampling factor.</param>
/// <param name="Chroma">The chroma layout and siting.</param>
/// <param name="Interlace">The presentation order of the fields.</param>
/// <param name="FrameRate">The exact number of frames per second, or default if unknown.</param>
/// <param name="SampleAspectRatio">The exact sample width divided by its height, or default if unknown.</param>
[System.Diagnostics.DebuggerDisplay("Yuv4Mpeg2Format: {ToString(),nq}")]
public readonly record struct Yuv4Mpeg2Format(
    int Width,
    int Height,
    Yuv4Mpeg2Chroma Chroma,
    Yuv4Mpeg2Interlace Interlace,
    Yuv4Mpeg2Ratio FrameRate,
    Yuv4Mpeg2Ratio SampleAspectRatio);
