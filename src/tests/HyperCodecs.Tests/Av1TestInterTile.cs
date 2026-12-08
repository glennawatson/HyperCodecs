// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Avif;
using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Writes the arithmetic coded tile of one 16 by 16 inter block, symbol by symbol, in the order the decoder reads them.</summary>
internal sealed class Av1TestInterTile
{
    /// <summary>The partition probability of a 16 by 16 block with no neighbours.</summary>
    private const int PartitionProbability = 0x3CED;

    /// <summary>The number of partition symbols of that block.</summary>
    private const int PartitionSymbols = 10;

    /// <summary>The probability that a block has a residual.</summary>
    private const int ResidualProbability = 31_671;

    /// <summary>The probability of the inter flag.</summary>
    private const int InterProbability = 806;

    /// <summary>The probability of the forward reference group.</summary>
    private const int ForwardGroup = 16_973;

    /// <summary>The probability of the backward reference group.</summary>
    private const int BackwardGroup = 16_751;

    /// <summary>The probability of the recent forward pair.</summary>
    private const int RecentForwardPair = 19_647;

    /// <summary>The probability of the last pair.</summary>
    private const int LastPair = 24_773;

    /// <summary>The probability of the golden pair.</summary>
    private const int GoldenPair = 11_014;

    /// <summary>The probability of the backward pair.</summary>
    private const int BackwardPair = 15_087;

    /// <summary>The probability of the explicit motion flag.</summary>
    private const int NewMotion = 24_035;

    /// <summary>The probability of the global motion flag.</summary>
    private const int GlobalMotion = 2_175;

    /// <summary>The probability of the global motion flag when the temporal scan finds nothing.</summary>
    private const int GlobalMotionWithoutCandidate = 1_054;

    /// <summary>The probability of the nearest motion flag.</summary>
    private const int NearestMotion = 23_974;

    /// <summary>The probability of an even binary symbol.</summary>
    private const int Half = 16_384;

    /// <summary>The probability of the first class zero magnitude bit.</summary>
    private const int ClassZeroBit = 27_648;

    /// <summary>The probability of the class zero high precision bit.</summary>
    private const int ClassZeroHigh = 20_480;

    /// <summary>The probability of the inter-intra flag of a 16 by 16 block.</summary>
    private const int InterIntraProbability = 0x6BCD;

    /// <summary>The first backward reference name.</summary>
    private const int Backward = 4;

    /// <summary>The alternate reference name.</summary>
    private const int Alternate = 6;

    /// <summary>The third forward reference name.</summary>
    private const int Last3 = 2;

    /// <summary>The joint code of a vertical component.</summary>
    private const int JointVertical = 2;

    /// <summary>The space for the coded tile.</summary>
    private const int Capacity = 64;

    /// <summary>Gets or sets a value indicating whether the block is split into smaller blocks.</summary>
    internal bool Split { get; set; }

    /// <summary>Gets or sets a value indicating whether the block skips its residual.</summary>
    internal bool Skip { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the block is predicted from another picture.</summary>
    internal bool Inter { get; set; } = true;

    /// <summary>Gets or sets the zero based reference name.</summary>
    internal int Reference { get; set; }

    /// <summary>Gets or sets a value indicating whether the block codes a motion vector.</summary>
    internal bool ExplicitMotion { get; set; }

    /// <summary>Gets or sets a value indicating whether the global motion of the block is the identity.</summary>
    internal bool IdentityGlobal { get; set; } = true;

    /// <summary>Gets or sets the vertical component, or none.</summary>
    internal Av1TestMotionComponent? Vertical { get; set; }

    /// <summary>Gets or sets the horizontal component, or none.</summary>
    internal Av1TestMotionComponent? Horizontal { get; set; }

    /// <summary>Gets or sets the frame motion options the tile is written for.</summary>
    internal Av1InterFrame Frame { get; set; }

    /// <summary>Gets or sets the sequence tools the tile is written for.</summary>
    internal Av1VideoTools Tools { get; set; }

    /// <summary>Gets or sets a value indicating whether the block mixes inter and intra prediction.</summary>
    internal bool InterIntra { get; set; }

    /// <summary>Gets the distribution of the motion vector joint.</summary>
    private static ReadOnlySpan<ushort> Joint => [0x1000, 0x2C00, 0x4B80, 0x8000];

    /// <summary>Gets the distribution of the motion magnitude class.</summary>
    private static ReadOnlySpan<ushort> Class => [0x7000, 0x7900, 0x7C72, 0x7E40, 0x7F27, 0x7F90, 0x7FE4, 0x7FF5, 0x7FFA, 0x7FFF, 0x8000];

    /// <summary>Gets the probabilities of the bits below the leading one of a larger class.</summary>
    private static ReadOnlySpan<ushort> ClassBits => [0x4400, 0x4600, 0x4A00, 0x5000, 0x5800, 0x6000, 0x7000, 0x7500, 0x7500, 0x7800];

    /// <summary>Gets the fraction distribution of a larger class.</summary>
    private static ReadOnlySpan<ushort> LargeFraction => [0x2000, 0x4400, 0x5300, 0x8000];

    /// <summary>Gets the fraction distribution of class zero with a zero whole part.</summary>
    private static ReadOnlySpan<ushort> ZeroFraction => [0x4000, 0x6000, 0x6800, 0x8000];

    /// <summary>Gets the fraction distribution of class zero with a whole part of one.</summary>
    private static ReadOnlySpan<ushort> OneFraction => [0x3000, 0x5300, 0x5E40, 0x8000];

    /// <summary>Gets a partition distribution whose first symbol is not zero.</summary>
    private static ReadOnlySpan<ushort> SplitPartition => [PartitionProbability, 0x4000, 0x4800, 0x5000, 0x5800, 0x6000, 0x6800, 0x7000, 0x7800, 0x8000];

    /// <summary>Gets the distribution of the first interpolation filter.</summary>
    private static ReadOnlySpan<ushort> Filter => [0x6E54, 0x7F60, 0x8000];

    /// <summary>Gets the distribution of the second interpolation filter.</summary>
    private static ReadOnlySpan<ushort> SecondFilter => [0x6B0B, 0x7F7C, 0x8000];

    /// <summary>Chooses the fraction distribution.</summary>
    /// <param name="magnitudeClass">The magnitude class.</param>
    /// <param name="whole">The whole part the decoder reads back.</param>
    /// <returns>The distribution.</returns>
    internal static ReadOnlySpan<ushort> Fraction(int magnitudeClass, int whole)
    {
        if (magnitudeClass != 0)
        {
            return LargeFraction;
        }

        return whole == 0 ? ZeroFraction : OneFraction;
    }

    /// <summary>Writes the whole part of a component.</summary>
    /// <param name="symbols">The tile writer.</param>
    /// <param name="component">The component.</param>
    /// <returns>The whole part the decoder reads back.</returns>
    internal static int WriteWhole(ref Av1SymbolWriter symbols, Av1TestMotionComponent component)
    {
        if (component.Class == 0)
        {
            symbols.WriteBit(ClassZeroBit, component.Whole);
            return component.Whole;
        }

        for (var bit = 0; bit < component.Class; bit++)
        {
            symbols.WriteBit(ClassBits[bit], (component.Whole >> bit) & 1);
        }

        return (1 << component.Class) | component.Whole;
    }

    /// <summary>Writes the tile.</summary>
    /// <returns>The coded bytes.</returns>
    internal byte[] Build()
    {
        var bytes = new byte[Capacity];
        var symbols = new Av1SymbolWriter(bytes);
        WriteBlock(ref symbols);
        return bytes[..symbols.Finish()];
    }

    /// <summary>Writes the block, stopping after the first symbol the decoder refuses.</summary>
    /// <param name="symbols">The tile writer.</param>
    private void WriteBlock(ref Av1SymbolWriter symbols)
    {
        if (Split)
        {
            symbols.Write(SplitPartition, 1);
            return;
        }

        symbols.WriteFirst(PartitionProbability, PartitionSymbols);
        symbols.WriteBit(ResidualProbability, Skip ? 1 : 0);
        if (!Skip)
        {
            return;
        }

        symbols.WriteBit(InterProbability, Inter ? 1 : 0);
        if (!Inter)
        {
            return;
        }

        WriteReference(ref symbols);
        WriteMotion(ref symbols);
        WriteTail(ref symbols);
    }

    /// <summary>Writes the single reference tree for the chosen name.</summary>
    /// <param name="symbols">The tile writer.</param>
    private void WriteReference(ref Av1SymbolWriter symbols)
    {
        var backward = Reference >= Backward;
        symbols.WriteBit(ForwardGroup, backward ? 1 : 0);
        if (backward)
        {
            var alternate = Reference == Alternate;
            symbols.WriteBit(BackwardGroup, alternate ? 1 : 0);
            if (!alternate)
            {
                symbols.WriteBit(BackwardPair, Reference - Backward);
            }

            return;
        }

        var late = Reference >= Last3;
        symbols.WriteBit(RecentForwardPair, late ? 1 : 0);
        symbols.WriteBit(late ? GoldenPair : LastPair, Reference - (late ? Last3 : 0));
    }

    /// <summary>Writes either a coded vector or the global motion choice.</summary>
    /// <param name="symbols">The tile writer.</param>
    private void WriteMotion(ref Av1SymbolWriter symbols)
    {
        if (ExplicitMotion)
        {
            symbols.WriteBit(NewMotion, 0);
            WriteVector(ref symbols);
            return;
        }

        symbols.WriteBit(NewMotion, 1);
        symbols.WriteBit(Frame.MissingTemporalMotion ? GlobalMotionWithoutCandidate : GlobalMotion, IdentityGlobal ? 0 : 1);
        if (!IdentityGlobal)
        {
            symbols.WriteBit(NearestMotion, 0);
        }
    }

    /// <summary>Writes the vector joint and its components.</summary>
    /// <param name="symbols">The tile writer.</param>
    private void WriteVector(ref Av1SymbolWriter symbols)
    {
        symbols.Write(Joint, (Vertical.HasValue ? JointVertical : 0) | (Horizontal.HasValue ? 1 : 0));
        if (Vertical is { } vertical)
        {
            WriteComponent(ref symbols, vertical);
        }

        if (Horizontal is { } horizontal)
        {
            WriteComponent(ref symbols, horizontal);
        }
    }

    /// <summary>Writes one vector component.</summary>
    /// <param name="symbols">The tile writer.</param>
    /// <param name="component">The component.</param>
    private void WriteComponent(ref Av1SymbolWriter symbols, Av1TestMotionComponent component)
    {
        symbols.WriteBit(Half, component.Negative ? 1 : 0);
        symbols.Write(Class, component.Class);
        var whole = WriteWhole(ref symbols, component);
        if (!Frame.IntegerMotion)
        {
            symbols.Write(Fraction(component.Class, whole), component.Fraction);
        }

        if (Frame.HighPrecision)
        {
            symbols.WriteBit(component.Class == 0 ? ClassZeroHigh : Half, component.High);
        }
    }

    /// <summary>Writes the inter-intra flag and the interpolation filters.</summary>
    /// <param name="symbols">The tile writer.</param>
    private void WriteTail(ref Av1SymbolWriter symbols)
    {
        if ((Tools & Av1VideoTools.InterIntra) != 0)
        {
            symbols.WriteBit(InterIntraProbability, InterIntra ? 1 : 0);
            if (InterIntra)
            {
                return;
            }
        }

        if (!Frame.SwitchableFilter || (!ExplicitMotion && IdentityGlobal))
        {
            return;
        }

        symbols.Write(Filter, 0);
        if ((Tools & Av1VideoTools.DualFilter) != 0)
        {
            symbols.Write(SecondFilter, 0);
        }
    }
}
