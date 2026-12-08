// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Sizes shared by the VP6 picture layout.</summary>
internal static class Vp6Geometry
{
    /// <summary>The width and height of a macroblock in luma samples.</summary>
    internal const int MacroblockSize = 16;

    /// <summary>The width and height of a transform block.</summary>
    internal const int BlockSize = 8;

    /// <summary>The number of blocks in a macroblock: four luma, one Cb and one Cr.</summary>
    internal const int BlocksPerMacroblock = 6;

    /// <summary>The number of luma blocks in a macroblock.</summary>
    internal const int LumaBlocks = 4;

    /// <summary>The index of the Cb block in a macroblock.</summary>
    internal const int ChromaBlueBlock = 4;

    /// <summary>The index of the Cr block in a macroblock.</summary>
    internal const int ChromaRedBlock = 5;

    /// <summary>The parts of a stored vector: x then y.</summary>
    internal const int VectorParts = 2;

    /// <summary>The picture rows between the rows of a field block.</summary>
    internal const int FieldRowStep = 2;

    /// <summary>Gets the plane of each block: luma, luma, luma, luma, Cb, Cr.</summary>
    internal static ReadOnlySpan<byte> BlockPlane => [0x00, 0x00, 0x00, 0x00, 0x01, 0x02];

    /// <summary>Gets the left-neighbour slot of each block.</summary>
    internal static ReadOnlySpan<byte> BlockLeftSlot => [0x00, 0x00, 0x01, 0x01, 0x02, 0x03];
}
