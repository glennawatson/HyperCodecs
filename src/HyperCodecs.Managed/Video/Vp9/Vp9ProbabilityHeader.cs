// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Applies VP9 section 6.3 probability updates for lossless keyframes.</summary>
internal static class Vp9ProbabilityHeader
{
    /// <summary>The number of encoded coefficient probabilities per intra plane group.</summary>
    internal const int CoefficientsPerPlane = 99;

    /// <summary>The number of coefficient probabilities retained for a lossless keyframe.</summary>
    internal const int Coefficients = CoefficientsPerPlane << 1;

    /// <summary>The number of skip contexts, depending on the two neighboring blocks.</summary>
    internal const int Skips = 3;

    /// <summary>The normalized probability maximum.</summary>
    private const int Maximum = 255;

    /// <summary>The probability of an unchanged model parameter.</summary>
    private const int Unchanged = 252;

    /// <summary>The literal width of the first two delta ranges.</summary>
    private const int FirstWidth = 4;

    /// <summary>The literal width of the third delta range.</summary>
    private const int ThirdWidth = 5;

    /// <summary>The literal width of the terminal delta prefix.</summary>
    private const int TerminalWidth = 7;

    /// <summary>The smallest terminal prefix requiring one more bit.</summary>
    private const int TerminalSplit = 65;

    /// <summary>Gets the remapping values defined in section 6.3.5.</summary>
    private static ReadOnlySpan<byte> Remap =>
    [
        0x07, 0x14, 0x21, 0x2E, 0x3B, 0x48, 0x55, 0x62, 0x6F, 0x7C, 0x89, 0x96, 0xA3, 0xB0, 0xBD,
        0xCA, 0xD7, 0xE4, 0xF1, 0xFE, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x08, 0x09, 0x0A, 0x0B,
        0x0C, 0x0D, 0x0E, 0x0F, 0x10, 0x11, 0x12, 0x13, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B,
        0x1C, 0x1D, 0x1E, 0x1F, 0x20, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x29, 0x2A, 0x2B,
        0x2C, 0x2D, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3A, 0x3C,
        0x3D, 0x3E, 0x3F, 0x40, 0x41, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x49, 0x4A, 0x4B, 0x4C,
        0x4D, 0x4E, 0x4F, 0x50, 0x51, 0x52, 0x53, 0x54, 0x56, 0x57, 0x58, 0x59, 0x5A, 0x5B, 0x5C,
        0x5D, 0x5E, 0x5F, 0x60, 0x61, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x6B, 0x6C,
        0x6D, 0x6E, 0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x7B, 0x7D,
        0x7E, 0x7F, 0x80, 0x81, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x8A, 0x8B, 0x8C, 0x8D,
        0x8E, 0x8F, 0x90, 0x91, 0x92, 0x93, 0x94, 0x95, 0x97, 0x98, 0x99, 0x9A, 0x9B, 0x9C, 0x9D,
        0x9E, 0x9F, 0xA0, 0xA1, 0xA2, 0xA4, 0xA5, 0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xAB, 0xAC, 0xAD,
        0xAE, 0xAF, 0xB1, 0xB2, 0xB3, 0xB4, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xBB, 0xBC, 0xBE,
        0xBF, 0xC0, 0xC1, 0xC2, 0xC3, 0xC4, 0xC5, 0xC6, 0xC7, 0xC8, 0xC9, 0xCB, 0xCC, 0xCD, 0xCE,
        0xCF, 0xD0, 0xD1, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD8, 0xD9, 0xDA, 0xDB, 0xDC, 0xDD, 0xDE,
        0xDF, 0xE0, 0xE1, 0xE2, 0xE3, 0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xEB, 0xEC, 0xED, 0xEE,
        0xEF, 0xF0, 0xF2, 0xF3, 0xF4, 0xF5, 0xF6, 0xF7, 0xF8, 0xF9, 0xFA, 0xFB, 0xFC, 0xFD, 0xFD,
    ];

    /// <summary>Reads the compressed header into the reusable coefficient and skip tables.</summary>
    /// <param name="data">The bounded compressed header.</param>
    /// <param name="coefficients">Receives luma and chroma intra coefficient probabilities.</param>
    /// <param name="skips">Receives the three skip probabilities.</param>
    internal static void Read(ReadOnlySpan<byte> data, Span<byte> coefficients, Span<byte> skips)
    {
        Vp9CoefficientTables.Default.CopyTo(coefficients);
        ReadOnlySpan<byte> defaultSkips = [0xC0, 0x80, 0x40];
        defaultSkips.CopyTo(skips);
        var reader = new Vp9BoolReader(data);
        if (reader.ReadBit())
        {
            ReadPlane(ref reader, coefficients[..CoefficientsPerPlane]);
            ReadPlane(ref reader, coefficients[CoefficientsPerPlane..]);
        }

        Update(ref reader, skips);
        reader.Finish("compressed header");
    }

    /// <summary>Updates the intra model and consumes the inter model in bitstream order.</summary>
    /// <param name="reader">The bounded probability stream.</param>
    /// <param name="plane">The intra model for one plane group.</param>
    private static void ReadPlane(scoped ref Vp9BoolReader reader, scoped Span<byte> plane)
    {
        Update(ref reader, plane);
        for (var index = 0; index < CoefficientsPerPlane; index++)
        {
            if (!reader.Read(Unchanged))
            {
                continue;
            }

            _ = ReadDelta(ref reader);
        }
    }

    /// <summary>Updates the parameters selected by the stream.</summary>
    /// <param name="reader">The bounded probability stream.</param>
    /// <param name="probabilities">The existing probabilities.</param>
    private static void Update(scoped ref Vp9BoolReader reader, scoped Span<byte> probabilities)
    {
        foreach (ref var probability in probabilities)
        {
            if (!reader.Read(Unchanged))
            {
                continue;
            }

            var delta = Remap[ReadDelta(ref reader)];
            var middle = probability - 1;
            probability = (byte)((middle << 1) <= Maximum
                ? 1 + Recenter(delta, middle)
                : Maximum - Recenter(delta, Maximum - 1 - middle));
        }
    }

    /// <summary>Reads a bounded terminal subexponential difference.</summary>
    /// <param name="reader">The bounded probability stream.</param>
    /// <returns>The unremapped difference.</returns>
    private static int ReadDelta(ref Vp9BoolReader reader)
    {
        if (!reader.ReadBit())
        {
            return reader.Literal(FirstWidth);
        }

        if (!reader.ReadBit())
        {
            return (1 << FirstWidth) + reader.Literal(FirstWidth);
        }

        if (!reader.ReadBit())
        {
            return (1 << ThirdWidth) + reader.Literal(ThirdWidth);
        }

        var value = reader.Literal(TerminalWidth);
        return value < TerminalSplit ? value + (1 << (ThirdWidth + 1)) : (value << 1) - 1 + reader.Literal(1);
    }

    /// <summary>Decodes an alternating distance around the existing probability.</summary>
    /// <param name="value">The remapped difference.</param>
    /// <param name="middle">The recentering point.</param>
    /// <returns>The resulting probability displacement.</returns>
    private static int Recenter(int value, int middle)
    {
        if (value > (middle << 1))
        {
            return value;
        }

        return (value & 1) != 0 ? middle - ((value + 1) >> 1) : middle + (value >> 1);
    }
}
