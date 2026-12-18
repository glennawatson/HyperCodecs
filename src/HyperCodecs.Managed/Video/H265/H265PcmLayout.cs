// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Represents an HEVC picture after padding it to complete PCM coding blocks.</summary>
/// <param name="CodedWidth">The padded width in luma samples.</param>
/// <param name="CodedHeight">The padded height in luma samples.</param>
/// <param name="CropRight">The right conformance window offset in chroma samples.</param>
/// <param name="CropBottom">The bottom conformance window offset in chroma samples.</param>
internal readonly record struct H265PcmLayout(int CodedWidth, int CodedHeight, int CropRight, int CropBottom)
{
    /// <summary>The base-2 logarithm of the side of a PCM luma block.</summary>
    internal const int BlockLog2 = 5;

    /// <summary>The side of a PCM luma block.</summary>
    internal const int BlockSide = 1 << BlockLog2;

    /// <summary>The ratio of luma dimensions to chroma dimensions.</summary>
    internal const int ChromaFactor = 2;

    /// <summary>A multiple of the block side below the Level 4.1 axis limit from Annex A.4.1.</summary>
    private const int MaximumSide = 4_096;

    /// <summary>The Level 4.1 limit on padded luma samples per picture.</summary>
    private const int MaximumSamples = 2_228_224;

    /// <summary>The mask of the bits below the next whole coding block.</summary>
    private const int BlockMask = BlockSide - 1;

    /// <summary>Creates a whole-block picture and expresses the padding with a conformance window.</summary>
    /// <param name="frame">The source in planar 4:2:0 form.</param>
    /// <returns>The layout for the sequence parameter set and slice.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An axis is odd, empty, or outside the encoder's Level 4.1 bounds.</exception>
    internal static H265PcmLayout Create(VideoFrame frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Width, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Height, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Width, MaximumSide, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Height, MaximumSide, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNotEqual((frame.Width | frame.Height) & 1, 0, nameof(frame));
        var width = (frame.Width + BlockMask) & ~BlockMask;
        var height = (frame.Height + BlockMask) & ~BlockMask;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width * height, MaximumSamples, nameof(frame));
        return new(width, height, (width - frame.Width) / ChromaFactor, (height - frame.Height) / ChromaFactor);
    }
}
