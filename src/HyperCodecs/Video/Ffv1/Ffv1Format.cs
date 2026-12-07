// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Describes the dimensions and plane arrangement shared by all packets in an FFV1 video.</summary>
/// <param name="Width">The frame width in samples, from 1 through 8,192.</param>
/// <param name="Height">The frame height in samples, from 1 through 8,192.</param>
/// <param name="PixelFormat">The arrangement of the packed, top-down sample planes.</param>
[System.Diagnostics.DebuggerDisplay("Ffv1Format: {ToString(),nq}")]
public readonly record struct Ffv1Format(int Width, int Height, Ffv1PixelFormat PixelFormat)
{
    /// <summary>Gets the entropy coding to use in the configuration record and every packet.</summary>
    public Ffv1Coding Coding { get; init; }

    /// <summary>Gets the precision of each sample, from 8 to 16 bits. Zero uses the default of 8.</summary>
    public int BitsPerSample
    {
        get => field == 0 ? VideoFrame.ByteSampleBits : field;
        init => field = value == VideoFrame.ByteSampleBits ? 0 : value;
    }
}
