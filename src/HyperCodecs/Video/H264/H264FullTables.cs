// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Fixed tables the macroblock decoder of the full H.264 engine uses.</summary>
internal static class H264FullTables
{
    /// <summary>Gets the quantiser increment of the 4:2:2 chroma average levels: the added offset of 3 steps (Equation 8-331).</summary>
    internal const int Chroma422QuantiserOffset = 3;

    /// <summary>Gets the number of luma 4x4 blocks across a macroblock.</summary>
    internal const int BlocksAcross = 4;

    /// <summary>Gets the number of samples across a 4x4 block.</summary>
    internal const int BlockSize = 4;

    /// <summary>Gets the number of samples across an 8x8 block.</summary>
    internal const int BigBlockSize = 8;

    /// <summary>Gets the number of samples in an 8x8 block.</summary>
    internal const int BigBlockSamples = 64;

    /// <summary>Gets the number of samples across a macroblock.</summary>
    internal const int MacroblockSize = 16;

    /// <summary>Gets the raster index of each position in the field scan of a 4x4 block (Table 8-13).</summary>
    internal static ReadOnlySpan<byte> FieldScan4x4 => [0x0, 0x4, 0x1, 0x8, 0xC, 0x5, 0x9, 0xD, 0x2, 0x6, 0xA, 0xE, 0x3, 0x7, 0xB, 0xF];

    /// <summary>Gets the raster index of each position in the field scan of an 8x8 block (Table 8-14).</summary>
    internal static ReadOnlySpan<byte> FieldScan8x8 =>
    [
        0x00, 0x08, 0x10, 0x01, 0x09, 0x18, 0x20, 0x11, 0x02, 0x19, 0x28, 0x30, 0x38, 0x21, 0x0A, 0x03,
        0x12, 0x29, 0x31, 0x39, 0x1A, 0x0B, 0x04, 0x13, 0x22, 0x2A, 0x32, 0x3A, 0x1B, 0x0C, 0x05, 0x14,
        0x23, 0x2B, 0x33, 0x3B, 0x1C, 0x0D, 0x06, 0x15, 0x24, 0x2C, 0x34, 0x3C, 0x1D, 0x0E, 0x16, 0x25,
        0x2D, 0x35, 0x3D, 0x1E, 0x07, 0x0F, 0x26, 0x2E, 0x36, 0x3E, 0x17, 0x1F, 0x27, 0x2F, 0x37, 0x3F,
    ];

    /// <summary>Gets the raster position, in a matrix 2 wide and 4 high, of each coefficient of the average levels of a 4:2:2 chroma component (Equation 8-330).</summary>
    internal static ReadOnlySpan<byte> Chroma422Scan => [0x0, 0x2, 0x1, 0x5, 0x3, 0x6, 0x4, 0x7];
}
