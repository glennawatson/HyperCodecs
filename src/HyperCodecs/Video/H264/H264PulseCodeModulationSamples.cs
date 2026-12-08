// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the samples of a macroblock that sends them as they are (I_PCM).</summary>
internal static class H264PulseCodeModulationSamples
{
    /// <summary>The count a block of raw samples is given, so the neighbours that follow see it as full.</summary>
    private const int FullBlock = 16;

    /// <summary>Reads the samples of a macroblock and records the macroblock as raw.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="reader">The bits, positioned before the alignment bits.</param>
    internal static void Read(H264Picture picture, H264CurrentMacroblock macroblock, ref MostSignificantBitReader reader)
    {
        reader.Align();
        var x = macroblock.X * H264Layout.MacroblockLuma;
        var y = macroblock.Y * H264Layout.MacroblockLuma;
        var stride = picture.LumaStride;
        for (var row = 0; row < H264Layout.MacroblockLuma; row++)
        {
            for (var column = 0; column < H264Layout.MacroblockLuma; column++)
            {
                picture.Luma[((y + row) * stride) + x + column] = (byte)reader.Read(H264Layout.SampleBits);
            }
        }

        ReadChroma(picture, macroblock, ref reader, picture.Blue);
        ReadChroma(picture, macroblock, ref reader, picture.Red);
        var address = macroblock.Address;
        picture.Kinds[address] = H264MacroblockKind.PulseCodeModulation;
        picture.Quantiser[address] = 0;
        Array.Fill(picture.IntraModes, (byte)H264IntraModes.AverageMode, address * H264Layout.LumaBlocks, H264Layout.LumaBlocks);
        Array.Fill(picture.Counts, (byte)FullBlock, address * H264Picture.CountsPerMacroblock, H264Picture.CountsPerMacroblock);
    }

    /// <summary>Reads the raw samples of one chroma component of a macroblock.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="reader">The bits.</param>
    /// <param name="plane">The chroma plane.</param>
    private static void ReadChroma(H264Picture picture, H264CurrentMacroblock macroblock, ref MostSignificantBitReader reader, byte[] plane)
    {
        var stride = picture.ChromaStride;
        for (var row = 0; row < H264Layout.MacroblockChroma; row++)
        {
            var start = (((macroblock.Y * H264Layout.MacroblockChroma) + row) * stride) + (macroblock.X * H264Layout.MacroblockChroma);
            for (var column = 0; column < H264Layout.MacroblockChroma; column++)
            {
                plane[start + column] = (byte)reader.Read(H264Layout.SampleBits);
            }
        }
    }
}
