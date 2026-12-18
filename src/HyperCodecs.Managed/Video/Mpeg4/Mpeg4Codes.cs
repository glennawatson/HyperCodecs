// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The variable-length codes of ISO/IEC 14496-2 Annex B, built once from their tables.</summary>
internal static class Mpeg4Codes
{
    /// <summary>The motion vector difference that has index zero in <see cref="MotionDifferences"/>.</summary>
    internal const int FirstMotionDifference = -32;

    /// <summary>The prefix code of the intra constant coefficient size for luminance blocks (Table B-13).</summary>
    internal static readonly PrefixCodeTable LuminanceSizes = new(LuminanceSizeLengths, LuminanceSizeCodes);

    /// <summary>The prefix code of the intra constant coefficient size for chrominance blocks (Table B-14).</summary>
    internal static readonly PrefixCodeTable ChrominanceSizes = new(ChrominanceSizeLengths, ChrominanceSizeCodes);

    /// <summary>The prefix code of the length of a sprite trajectory value (Table B-12).</summary>
    internal static readonly PrefixCodeTable SpriteLengths = new(SpriteLengthLengths, SpriteLengthCodes);

    /// <summary>The prefix code of a motion vector difference, indexed from <see cref="FirstMotionDifference"/>.</summary>
    internal static readonly PrefixCodeTable MotionDifferences = CreateMotionDifferences();

    /// <summary>The prefix code of the macroblock type of a bidirectional picture (Table B-4).</summary>
    internal static readonly PrefixCodeTable BidirectionalTypes = new(BidirectionalTypeLengths, BidirectionalTypeCodes);

    /// <summary>The inter coefficient code (Table B-16), which is the H.263 coefficient code.</summary>
    internal static readonly Mpeg4RunLevelTable Inter = new(
        H263CoefficientCodes.Lengths,
        H263CoefficientCodes.Codewords,
        H263CoefficientCodes.Runs,
        H263CoefficientCodes.Levels,
        InterFirstLast);

    /// <summary>The intra coefficient code (Table B-17).</summary>
    internal static readonly Mpeg4RunLevelTable Intra = new(
        Mpeg4RunLevelData.IntraLengths,
        Mpeg4RunLevelData.IntraCodewords,
        Mpeg4RunLevelData.IntraRuns,
        Mpeg4RunLevelData.IntraLevels,
        IntraFirstLast);

    /// <summary>The reversible intra coefficient code (Table B-24).</summary>
    internal static readonly Mpeg4RunLevelTable ReversibleIntra = new(
        Mpeg4RunLevelData.ReversibleIntraLengths,
        Mpeg4RunLevelData.ReversibleIntraCodewords,
        Mpeg4RunLevelData.ReversibleIntraRuns,
        Mpeg4RunLevelData.ReversibleIntraLevels,
        ReversibleFirstLast);

    /// <summary>The reversible inter coefficient code (Table B-23).</summary>
    internal static readonly Mpeg4RunLevelTable ReversibleInter = new(
        Mpeg4RunLevelData.ReversibleInterLengths,
        Mpeg4RunLevelData.ReversibleInterCodewords,
        Mpeg4RunLevelData.ReversibleInterRuns,
        Mpeg4RunLevelData.ReversibleInterLevels,
        ReversibleFirstLast);

    /// <summary>The index of the first H.263 inter coefficient event that ends its block.</summary>
    private const int InterFirstLast = 0x3A;

    /// <summary>The index of the first MPEG-4 intra coefficient event that ends its block.</summary>
    private const int IntraFirstLast = 0x43;

    /// <summary>The index of the first reversible coefficient event that ends its block.</summary>
    private const int ReversibleFirstLast = 0x67;

    /// <summary>The code length of the largest motion vector difference.</summary>
    private const int LargestDifferenceLength = 0x0D;

    /// <summary>The code of the motion vector difference of +32, which H.263 omits because it equals -32.</summary>
    private const uint LargestDifferenceCode = 4;

    /// <summary>Gets the code lengths of the luminance constant coefficient sizes 0 to 12.</summary>
    private static ReadOnlySpan<byte> LuminanceSizeLengths => [0x03, 0x02, 0x02, 0x03, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B];

    /// <summary>Gets the code words of the luminance constant coefficient sizes 0 to 12.</summary>
    private static ReadOnlySpan<uint> LuminanceSizeCodes => [0x3, 0x3, 0x2, 0x2, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1];

    /// <summary>Gets the code lengths of the chrominance constant coefficient sizes 0 to 12.</summary>
    private static ReadOnlySpan<byte> ChrominanceSizeLengths => [0x02, 0x02, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C];

    /// <summary>Gets the code words of the chrominance constant coefficient sizes 0 to 12.</summary>
    private static ReadOnlySpan<uint> ChrominanceSizeCodes => [0x3, 0x2, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1];

    /// <summary>Gets the code lengths of the sprite trajectory value sizes 0 to 14.</summary>
    private static ReadOnlySpan<byte> SpriteLengthLengths => [0x02, 0x03, 0x03, 0x03, 0x03, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C];

    /// <summary>Gets the code words of the sprite trajectory value sizes 0 to 14.</summary>
    private static ReadOnlySpan<uint> SpriteLengthCodes => [0x0, 0x2, 0x3, 0x4, 0x5, 0x6, 0xE, 0x1E, 0x3E, 0x7E, 0xFE, 0x1FE, 0x3FE, 0x7FE, 0xFFE];

    /// <summary>Gets the code lengths of the direct, interpolated, backward and forward macroblock types.</summary>
    private static ReadOnlySpan<byte> BidirectionalTypeLengths => [0x01, 0x02, 0x03, 0x04];

    /// <summary>Gets the code words of the direct, interpolated, backward and forward macroblock types.</summary>
    private static ReadOnlySpan<uint> BidirectionalTypeCodes => [0x1, 0x1, 0x1, 0x1];

    /// <summary>Builds the motion vector difference code from the H.263 code and the one word it lacks.</summary>
    /// <returns>The prefix code.</returns>
    private static PrefixCodeTable CreateMotionDifferences()
    {
        var lengths = new byte[H263PictureCodes.MotionDifferenceLengths.Length + 1];
        var codes = new uint[lengths.Length];
        H263PictureCodes.MotionDifferenceLengths.CopyTo(lengths);
        H263PictureCodes.MotionDifferenceCodes.CopyTo(codes);
        lengths[^1] = LargestDifferenceLength;
        codes[^1] = LargestDifferenceCode;
        return new(lengths, codes);
    }
}
