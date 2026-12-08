// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>Shares the normative average entropy tables between the bitstream reader and writer.</summary>
internal static class JpegXrAverageCodebook
{
    /// <summary>Gets the luma and chroma presence code widths in Table 51 symbol order.</summary>
    internal static ReadOnlySpan<byte> PresenceLengths => [0x2, 0x3, 0x5, 0x4, 0x2, 0x3, 0x5, 0x3];

    /// <summary>Gets the right-aligned luma and chroma presence codes in Table 51 symbol order.</summary>
    internal static ReadOnlySpan<uint> PresenceCodes => [0b10, 0b001, 0b00001, 0b0001, 0b11, 0b010, 0b00000, 0b011];

    /// <summary>Gets the first absolute-level table's code widths in Table 52 symbol order.</summary>
    internal static ReadOnlySpan<byte> LevelLengths0 => [0x2, 0x2, 0x2, 0x3, 0x4, 0x5, 0x5];

    /// <summary>Gets the first absolute-level table's right-aligned codes.</summary>
    internal static ReadOnlySpan<uint> LevelCodes0 => [0b01, 0b10, 0b11, 0b001, 0b0001, 0b00000, 0b00001];

    /// <summary>Gets the alternate absolute-level table's code widths in Table 52 symbol order.</summary>
    internal static ReadOnlySpan<byte> LevelLengths1 => [0x1, 0x2, 0x3, 0x4, 0x5, 0x6, 0x6];

    /// <summary>Gets the alternate absolute-level table's right-aligned codes.</summary>
    internal static ReadOnlySpan<uint> LevelCodes1 => [0b1, 0b01, 0b001, 0b0001, 0b00001, 0b000000, 0b000001];

    /// <summary>Gets the smallest magnitude for each non-escape level symbol in Table 50.</summary>
    internal static ReadOnlySpan<byte> LevelBase => [0x2, 0x3, 0x4, 0x6, 0xA, 0xE];

    /// <summary>Gets the fixed number of additional bits for each non-escape level symbol.</summary>
    internal static ReadOnlySpan<byte> LevelRefinement => [0, 0, 1, 0x2, 0x2, 0x2];
}
