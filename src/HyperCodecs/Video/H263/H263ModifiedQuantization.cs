// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Defines quantizer updates and extended levels from H.263 Annex T.</summary>
internal static class H263ModifiedQuantization
{
    /// <summary>The first quantizer too large to allow an extended level.</summary>
    internal const int ExtendedLevelQuantizerLimit = 8;

    /// <summary>The exclusive bound on the inverse-quantized magnitude before clipping.</summary>
    internal const int ReconstructionLimit = 4_096;

    /// <summary>The escape byte followed by the extended level.</summary>
    internal const byte ExtendedLevelMarker = 0x80;

    /// <summary>The signed width of an extended level.</summary>
    private const int ExtendedLevelBits = 11;

    /// <summary>The number of positions by which a level rotates on the wire.</summary>
    private const int Rotation = 5;

    /// <summary>Gets the chroma quantizers in Table T.2, indexed by luma quantizer.</summary>
    private static ReadOnlySpan<byte> ChromaQuantizers =>
        [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x06, 0x07, 0x08, 0x09, 0x09, 0x0A, 0x0A, 0x0B, 0x0B,
         0x0C, 0x0C, 0x0C, 0x0D, 0x0D, 0x0D, 0x0E, 0x0E, 0x0E, 0x0E, 0x0E, 0x0F, 0x0F, 0x0F, 0x0F, 0x0F];

    /// <summary>Reads the two-bit differential or six-bit absolute DQUANT field.</summary>
    /// <param name="bits">The reader at DQUANT.</param>
    /// <param name="previous">The running luma quantizer.</param>
    /// <returns>The new luma quantizer.</returns>
    /// <exception cref="InvalidDataException">The quantizer is zero or the field is truncated.</exception>
    internal static int ReadChange(scoped ref MostSignificantBitReader bits, int previous)
    {
        var quantizer = bits.ReadBit() ? GetSmallStep(previous, bits.ReadBit()) : (int)bits.Read(H263GroupHeader.QuantizerBits);
        return quantizer != 0 && !bits.IsOverrun ? quantizer : throw new InvalidDataException("Invalid H.263 modified quantizer update.");
    }

    /// <summary>Writes a quantizer update with the shortest available syntax.</summary>
    /// <param name="writer">The output at DQUANT.</param>
    /// <param name="previous">The running luma quantizer.</param>
    /// <param name="next">The new luma quantizer.</param>
    internal static void WriteChange(scoped ref MostSignificantBitWriter writer, int previous, int next)
    {
        const int DifferentialBits = 2;
        const uint DifferentialPrefix = 0b10;
        if (next == GetSmallStep(previous, false))
        {
            writer.Write(DifferentialPrefix, DifferentialBits);
        }
        else if (next == GetSmallStep(previous, true))
        {
            writer.Write(DifferentialPrefix | 1, DifferentialBits);
        }
        else
        {
            writer.Write((uint)next, H263GroupHeader.QuantizerBits + 1);
        }
    }

    /// <summary>Gets the quantizer for the last two blocks of a macroblock.</summary>
    /// <param name="lumaQuantizer">The signalled luma quantizer.</param>
    /// <returns>The corresponding chroma quantizer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetChromaQuantizer(int lumaQuantizer) => ChromaQuantizers[lumaQuantizer];

    /// <summary>Reads and sign-extends a level after undoing its rotation.</summary>
    /// <param name="bits">The reader at EXTENDED-LEVEL.</param>
    /// <returns>The signed transform level.</returns>
    internal static int ReadExtendedLevel(scoped ref MostSignificantBitReader bits)
    {
        const int LowBits = ExtendedLevelBits - Rotation;
        const int LowMask = (1 << LowBits) - 1;
        const int SignBit = 1 << (ExtendedLevelBits - 1);
        var rotated = (int)bits.Read(ExtendedLevelBits);
        var magnitudeBits = ((rotated & LowMask) << Rotation) | (rotated >> LowBits);
        return (magnitudeBits ^ SignBit) - SignBit;
    }

    /// <summary>Writes a signed level with the rotation that prevents start code emulation.</summary>
    /// <param name="writer">The output after the extended escape marker.</param>
    /// <param name="level">The signed extended level.</param>
    internal static void WriteExtendedLevel(scoped ref MostSignificantBitWriter writer, int level)
    {
        const int LevelMask = (1 << ExtendedLevelBits) - 1;
        const int RotationMask = (1 << Rotation) - 1;
        var levelBits = (uint)level & LevelMask;
        writer.Write((levelBits >> Rotation) | ((levelBits & RotationMask) << (ExtendedLevelBits - Rotation)), ExtendedLevelBits);
    }

    /// <summary>Looks up a differential transition from Table T.1.</summary>
    /// <param name="previous">The current luma quantizer.</param>
    /// <param name="upperCode">Whether the last bit of the code is one.</param>
    /// <returns>The new quantizer after the transition.</returns>
    private static int GetSmallStep(int previous, bool upperCode)
    {
        ReadOnlySpan<byte> lower =
            [0x00, 0x03, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x09, 0x0A, 0x0B, 0x0C, 0x0D,
             0x0E, 0x0F, 0x10, 0x11, 0x12, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x1C];
        ReadOnlySpan<byte> upper =
            [0x00, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0D, 0x0E, 0x0F, 0x10, 0x11,
             0x12, 0x13, 0x14, 0x15, 0x16, 0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x1F, 0x1F, 0x1A];
        return (upperCode ? upper : lower)[previous];
    }
}
