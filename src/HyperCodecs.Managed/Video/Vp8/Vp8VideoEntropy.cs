// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Views a frame's adaptive probability tables in a single contiguous buffer.</summary>
internal readonly ref struct Vp8VideoEntropy
{
    /// <summary>The combined byte size of the adaptive probability tables.</summary>
    internal const int Size = MotionOffset + Vp8MotionCoding.TableSize;

    /// <summary>The first byte of the luma intra probability table.</summary>
    private const int LumaOffset = Vp8KeyHeader.CoefficientProbabilities;

    /// <summary>The first byte of the chroma intra probability table.</summary>
    private const int ChromaOffset = LumaOffset + 4;

    /// <summary>The first byte of the motion probability table.</summary>
    private const int MotionOffset = ChromaOffset + 3;

    /// <summary>The number of bits in an explicitly coded probability.</summary>
    private const int ProbabilityBits = 8;

    /// <summary>The current frame's adaptive probability storage.</summary>
    private readonly Span<byte> _tables;

    /// <summary>Initializes a new instance of the <see cref="Vp8VideoEntropy"/> struct.</summary>
    /// <param name="tables">The writable per-frame tables.</param>
    internal Vp8VideoEntropy(Span<byte> tables) => _tables = tables;

    /// <summary>Gets the coefficient token probabilities.</summary>
    internal Span<byte> Coefficients => _tables[..LumaOffset];

    /// <summary>Gets the interframe luma intra mode probabilities.</summary>
    internal Span<byte> Luma => _tables[LumaOffset..ChromaOffset];

    /// <summary>Gets the interframe chroma intra mode probabilities.</summary>
    internal Span<byte> Chroma => _tables[ChromaOffset..MotionOffset];

    /// <summary>Gets the motion vector probabilities, rows first.</summary>
    internal Span<byte> Motion => _tables[MotionOffset..];

    /// <summary>Reads coefficient probability updates using the fixed update model.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="probabilities">The active boolean probability table.</param>
    internal static void ReadCoefficients(scoped ref Vp8Boolean bits, scoped Span<byte> probabilities)
    {
        var updates = Vp8Tables.CoefficientUpdates;
        for (var index = 0; index < probabilities.Length; index++)
        {
            if (bits.Read(updates[index]) != 0)
            {
                probabilities[index] = (byte)bits.Literal(ProbabilityBits);
            }
        }
    }

    /// <summary>Reads interframe prediction flags and updates their adaptive mode tables.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="entropy">The current frame's adaptive probabilities.</param>
    /// <returns>The intra and reference selection probabilities for the current frame.</returns>
    internal static Vp8InterProbabilities ReadInter(scoped ref Vp8Boolean bits, scoped Vp8VideoEntropy entropy)
    {
        var flags = new Vp8InterProbabilities(bits.Literal(ProbabilityBits), bits.Literal(ProbabilityBits), bits.Literal(ProbabilityBits));
        ReadModes(ref bits, entropy.Luma);
        ReadModes(ref bits, entropy.Chroma);
        Vp8MotionCoding.Update(ref bits, entropy.Motion);
        return flags;
    }

    /// <summary>Updates intra probabilities when the leading flag permits it.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="table">The motion or prediction probabilities in bitstream order.</param>
    internal static void ReadModes(scoped ref Vp8Boolean bits, scoped Span<byte> table)
    {
        if (!bits.Flag())
        {
            return;
        }

        for (var index = 0; index < table.Length; index++)
        {
            table[index] = (byte)bits.Literal(ProbabilityBits);
        }
    }

    /// <summary>Restores the codec-defined keyframe defaults.</summary>
    internal void Reset()
    {
        ReadOnlySpan<byte> modes = [0x70, 0x56, 0x8C, 0x25, 0xA2, 0x65, 0xCC];
        Vp8Tables.CoefficientDefaults.CopyTo(Coefficients);
        modes.CopyTo(_tables[LumaOffset..MotionOffset]);
        Vp8MotionCoding.Defaults.CopyTo(Motion);
    }
}
