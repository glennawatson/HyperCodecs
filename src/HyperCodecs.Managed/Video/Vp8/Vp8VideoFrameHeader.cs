// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>The compressed VP8 header values used after parsing packet-wide state.</summary>
/// <param name="Key">Whether the frame is independently coded.</param>
/// <param name="Version">The coded VP8 feature version.</param>
/// <param name="PartitionCount">The number of coefficient partitions.</param>
/// <param name="SkipProbability">The probability of coded coefficients, or negative when no skip flag is sent.</param>
/// <param name="Inter">The inter prediction reference probabilities.</param>
/// <param name="References">The reference refresh operations and motion signs.</param>
internal readonly record struct Vp8VideoFrameHeader(
    bool Key,
    int Version,
    int PartitionCount,
    int SkipProbability,
    Vp8InterProbabilities Inter,
    Vp8ReferenceUpdate References)
{
    /// <summary>The number of bits in the coefficient partition exponent.</summary>
    private const int PartitionBits = 2;

    /// <summary>The number of bits in an explicitly coded probability.</summary>
    private const int ProbabilityBits = 8;

    /// <summary>Reads RFC 6386 §9 control partition fields in their wire order.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="tag">The validated uncompressed frame header.</param>
    /// <param name="picture">The current decoder's retained workspace.</param>
    /// <param name="entropy">The current frame's adaptive probabilities.</param>
    /// <param name="dequantization">Receives the resolved dequantization multipliers by segment.</param>
    /// <returns>The decoded values for the current frame or prediction unit.</returns>
    internal static Vp8VideoFrameHeader Read(
        scoped ref Vp8Boolean bits,
        in Vp8VideoTag tag,
        Vp8VideoPicture picture,
        scoped Vp8VideoEntropy entropy,
        scoped Span<Vp8Quantization> dequantization)
    {
        if (tag.Key)
        {
            ReadKeyColor(ref bits);
        }

        picture.Segments.Read(ref bits);
        picture.Filter.Read(ref bits);
        var count = 1 << bits.Literal(PartitionBits);
        var quantizer = Vp8VideoQuantizers.Read(ref bits);
        for (var segment = 0; segment < dequantization.Length; segment++)
        {
            dequantization[segment] = quantizer.Resolve(picture.Segments.Quantizer(segment, quantizer.Index));
        }

        var references = Vp8ReferenceUpdate.Read(ref bits, tag.Key);
        Vp8VideoEntropy.ReadCoefficients(ref bits, entropy.Coefficients);
        var skip = bits.Flag() ? bits.Literal(ProbabilityBits) : -1;
        var inter = tag.Key ? default : Vp8VideoEntropy.ReadInter(ref bits, entropy);
        return new(tag.Key, tag.Version, count, skip, inter, references);
    }

    /// <summary>Verifies the keyframe color space and consumes the clamping flag.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <exception cref="InvalidDataException">The keyframe color space is reserved.</exception>
    private static void ReadKeyColor(scoped ref Vp8Boolean bits)
    {
        if (bits.Flag())
        {
            throw new InvalidDataException("Reserved VP8 color space.");
        }

        _ = bits.Flag(); // Clamping is safe even when the encoder guarantees it.
    }
}
