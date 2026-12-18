// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Sets up the macroblock about to be decoded as an inter macroblock.</summary>
internal static class H264InterMacroblock
{
    /// <summary>Makes the macroblock an inter macroblock with no motion, residual or neighbour context yet.</summary>
    /// <param name="macroblock">The macroblock being decoded.</param>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="address">The macroblock's address.</param>
    internal static void Begin(H264CurrentMacroblock macroblock, H264Picture picture, int slice, int address)
    {
        macroblock.Address = address;
        macroblock.X = address % picture.MacroblockWidth;
        macroblock.Y = address / picture.MacroblockWidth;
        macroblock.Kind = H264MacroblockKind.Inter;
        macroblock.CodedBlockPatternLuma = 0;
        macroblock.CodedBlockPatternChroma = 0;
        macroblock.ClearCoefficients();
        picture.SliceOfMacroblock[address] = slice;
        picture.Kinds[address] = H264MacroblockKind.Inter;
        Array.Clear(picture.Counts, address * H264Picture.CountsPerMacroblock, H264Picture.CountsPerMacroblock);
        picture.ClearMotion(address);
    }

    /// <summary>Does what <see cref="Begin"/> does and also clears what the CABAC contexts of the neighbours read.</summary>
    /// <param name="macroblock">The macroblock being decoded.</param>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="address">The macroblock's address.</param>
    internal static void BeginContextAdaptiveBinaryArithmeticCoding(H264CurrentMacroblock macroblock, H264Picture picture, int slice, int address)
    {
        Begin(macroblock, picture, slice, address);
        picture.CodedBlockPattern[address] = 0;
        picture.ChromaModes[address] = 0;
        picture.AverageFlags[address] = 0;
    }
}
