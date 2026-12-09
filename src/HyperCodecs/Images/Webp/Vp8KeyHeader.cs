// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Reads a standalone, unsegmented VP8 keyframe with one coefficient partition.</summary>
/// <param name="Quantization">The frame dequantization factors.</param>
/// <param name="SkipProbability">The probability of a macroblock having coefficients, or minus one if not coded.</param>
/// <param name="LoopFilter">The keyframe's in-loop filter settings.</param>
internal readonly record struct Vp8KeyHeader(Vp8Quantization Quantization, int SkipProbability, Vp8LoopFilterSettings LoopFilter)
{
    /// <summary>The common frame tag and keyframe-specific size fields.</summary>
    internal const int PrefixBytes = 10;

    /// <summary>The number of coefficient token probabilities.</summary>
    internal const int CoefficientProbabilities = 4 * 8 * 3 * 11;

    /// <summary>The first bit of the control partition length.</summary>
    private const int PartitionShift = 5;

    /// <summary>The shift of the version from the frame tag.</summary>
    private const int VersionShift = 1;

    /// <summary>The mask for the version field after shifting.</summary>
    private const int VersionMask = 7;

    /// <summary>The largest defined VP8 version.</summary>
    private const int MaximumVersion = 3;

    /// <summary>The number of bits used for a coefficient or skip probability.</summary>
    private const int ProbabilityBits = 8;

    /// <summary>The number of bits used to store the coefficient partition count exponent.</summary>
    private const int PartitionCountBits = 2;

    /// <summary>Reads the bounded byte length of the frame's control partition.</summary>
    /// <param name="frame">The validated VP8 payload.</param>
    /// <returns>The number of bytes after the uncompressed header.</returns>
    /// <exception cref="InvalidDataException">The partition length exceeds the frame.</exception>
    /// <exception cref="NotSupportedException">The keyframe version is reserved.</exception>
    internal static int PartitionLength(ReadOnlySpan<byte> frame)
    {
        var tag = WebpContainer.ReadUInt24(frame);
        if (((tag >> VersionShift) & VersionMask) > MaximumVersion)
        {
            throw new NotSupportedException("Reserved VP8 keyframe version.");
        }

        var length = tag >> PartitionShift;
        if (length > frame.Length - PrefixBytes)
        {
            throw new InvalidDataException("VP8 control partition exceeds its frame.");
        }

        return length;
    }

    /// <summary>Reads the compressed frame header and updates the token probabilities.</summary>
    /// <param name="bits">The control partition decoder.</param>
    /// <param name="probabilities">The buffer for token probabilities.</param>
    /// <returns>The remaining frame settings.</returns>
    internal static Vp8KeyHeader Read(scoped ref Vp8Boolean bits, scoped Span<byte> probabilities)
    {
        var loopFilter = ReadProfile(ref bits);
        var quantization = Vp8Quantization.Read(ref bits);
        _ = bits.Flag(); // Entropy refresh has no effect on a standalone keyframe.
        ReadProbabilities(ref bits, probabilities);
        return new(quantization, bits.Flag() ? bits.Literal(ProbabilityBits) : -1, loopFilter);
    }

    /// <summary>Checks the supported still keyframe profile and consumes its filter fields.</summary>
    /// <param name="bits">The control partition decoder.</param>
    /// <returns>The decoded loop filter settings.</returns>
    /// <exception cref="NotSupportedException">The keyframe uses an unsupported profile feature.</exception>
    private static Vp8LoopFilterSettings ReadProfile(scoped ref Vp8Boolean bits)
    {
        if (bits.Flag())
        {
            throw new NotSupportedException("Reserved VP8 color space.");
        }

        _ = bits.Flag();
        if (bits.Flag())
        {
            throw new NotSupportedException("Segmented VP8 keyframes are not supported.");
        }

        var loopFilter = Vp8LoopFilterSettings.Read(ref bits);
        if (bits.Literal(PartitionCountBits) != 0)
        {
            throw new NotSupportedException("VP8 keyframes with multiple coefficient partitions are not supported.");
        }

        return loopFilter;
    }

    /// <summary>Applies probability updates in wire order.</summary>
    /// <param name="bits">The control partition decoder.</param>
    /// <param name="probabilities">The storage for the updated probabilities.</param>
    private static void ReadProbabilities(scoped ref Vp8Boolean bits, scoped Span<byte> probabilities)
    {
        Vp8Tables.CoefficientDefaults.CopyTo(probabilities);
        var updates = Vp8Tables.CoefficientUpdates;
        for (var index = 0; index < updates.Length; index++)
        {
            if (bits.Read(updates[index]) != 0)
            {
                probabilities[index] = (byte)bits.Literal(ProbabilityBits);
            }
        }
    }
}
