// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Video.Av1;

/// <summary>Reconstructs a single skipped monochrome inter prediction block.</summary>
internal static class Av1InterTile
{
    /// <summary>The is-inter probability with no spatial neighbours.</summary>
    private const int IsInter = 806;

    /// <summary>The new-MV probability with no matches in the motion stack.</summary>
    private const int NewMotion = 24_035;

    /// <summary>The global-MV probability with no temporal motion projection.</summary>
    private const int GlobalMotion = 2_175;

    /// <summary>The global-MV probability when a temporal scan finds no matching motion.</summary>
    private const int GlobalMotionWithoutCandidate = 1_054;

    /// <summary>The nearest-MV probability with no matches in the motion stack.</summary>
    private const int NearestMotion = 23_974;

    /// <summary>The largest square block that can combine an inter predictor with an intra predictor.</summary>
    private const int MaximumInterIntra = 32;

    /// <summary>Reads a skipped inter block and copies the predicted luma from a live AV1 reference.</summary>
    /// <param name="tile">The compressed tile-group bytes.</param>
    /// <param name="sequence">The shared coding tools.</param>
    /// <param name="header">The frame reference and tile syntax.</param>
    /// <param name="size">The visible frame dimensions.</param>
    /// <param name="references">The decoder's reference storage.</param>
    /// <param name="output">Receives the native luma.</param>
    /// <param name="cancellationToken">Cancels before writing a picture or between translated rows.</param>
    /// <exception cref="NotSupportedException">The tile requires another block or residuals or prediction modes outside the implemented subset.</exception>
    internal static void Decode(
        ReadOnlySpan<byte> tile,
        in Av1VideoSequence sequence,
        in Av1VideoFrameHeader header,
        ImageSize size,
        Av1ReferenceState references,
        Span<byte> output,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var block = Av1StillBlock.GetSquareBlockSize(Av1StillBlock.Pad(size));
        var context = Av1Palette.GetBlockContext(block);
        var symbols = new Av1SymbolReader(tile, header.Tile.UpdateCumulativeDistribution);
        if (!symbols.TryReadFirst(Av1StillBlock.UnsplitProbabilities[context], Av1StillBlock.PartitionAlphabets[context])
            || symbols.ReadBit(Av1StillBlock.ResidualProbability) == 0 || symbols.ReadBit(IsInter) == 0)
        {
            throw new NotSupportedException("Managed AV1 inter decoding requires one skipped inter prediction block.");
        }

        var reference = ReadReference(ref symbols);
        var motion = ReadMotion(ref symbols, header.Inter, out var identityGlobal);
        CheckInterIntra(ref symbols, sequence, block, context);
        ReadInterpolation(ref symbols, sequence, header.Inter.SwitchableFilter && !identityGlobal);
        symbols.Finish(cancellationToken);
        var luma = references.Read(header.Inter.GetSlot(reference));
        Av1IntegerPrediction.Copy(luma, output, size, motion, cancellationToken);
    }

    /// <summary>Reads the named reference from the single-reference binary tree.</summary>
    /// <param name="symbols">The arithmetic reader after the inter flag.</param>
    /// <returns>The zero-based reference name in LAST through ALTREF order.</returns>
    private static int ReadReference(ref Av1SymbolReader symbols)
    {
        const int Last3 = 2;
        const int Backward = 4;
        const int Alternate = 6;

        // AV1 §10.4.2, Default_Single_Ref_Cdf, equal neighbour-reference counts.
        const int ForwardGroup = 16_973;
        const int BackwardGroup = 16_751;
        const int RecentForwardPair = 19_647;
        const int LastPair = 24_773;
        const int GoldenPair = 11_014;
        const int BackwardPair = 15_087;

        if (symbols.ReadBit(ForwardGroup) != 0)
        {
            return symbols.ReadBit(BackwardGroup) != 0 ? Alternate : Backward + symbols.ReadBit(BackwardPair);
        }

        return symbols.ReadBit(RecentForwardPair) == 0 ? symbols.ReadBit(LastPair) : Last3 + symbols.ReadBit(GoldenPair);
    }

    /// <summary>Reads the inter mode and derives motion from the isolated block's zero predictor.</summary>
    /// <param name="symbols">The arithmetic reader after reference selection.</param>
    /// <param name="frame">The allowed motion precision.</param>
    /// <param name="identityGlobal">Receives whether the block selects the identity global transform.</param>
    /// <returns>The whole-pixel motion vector.</returns>
    private static Av1MotionVector ReadMotion(ref Av1SymbolReader symbols, Av1InterFrame frame, out bool identityGlobal)
    {
        identityGlobal = false;
        if (symbols.ReadBit(NewMotion) == 0)
        {
            return Av1MotionReader.Read(ref symbols, frame);
        }

        // The initial temporal scan sets ZeroMvContext to one when no field entry exists (AV1 §7.10.2.6).
        identityGlobal = symbols.ReadBit(frame.MissingTemporalMotion ? GlobalMotionWithoutCandidate : GlobalMotion) == 0;
        if (!identityGlobal)
        {
            _ = symbols.ReadBit(NearestMotion); // Near and nearest both inherit zero without causal or temporal neighbours.
        }

        return default;
    }

    /// <summary>Consumes switchable filter choices even though whole-pixel prediction does not convolve samples.</summary>
    /// <param name="symbols">The arithmetic reader after the motion mode.</param>
    /// <param name="sequence">The sequence filter signalling mode.</param>
    /// <param name="switchable">Whether this particular block signals one or two filters.</param>
    private static void ReadInterpolation(ref Av1SymbolReader symbols, in Av1VideoSequence sequence, bool switchable)
    {
        if (!switchable)
        {
            return;
        }

        // AV1 §8.3.2 and §10.4.2: the default contexts with no above or left neighbour.
        _ = symbols.Read([0x6E54, 0x7F60, 0x8000]);
        if ((sequence.Tools & Av1VideoTools.DualFilter) == 0)
        {
            return;
        }

        _ = symbols.Read([0x6B0B, 0x7F7C, 0x8000]);
    }

    /// <summary>Consumes the optional inter-intra flag of an eligible block.</summary>
    /// <param name="symbols">The arithmetic reader after the motion vector.</param>
    /// <param name="sequence">The optional prediction tools.</param>
    /// <param name="block">The square block dimension.</param>
    /// <param name="context">The size group starting with 8-by-8.</param>
    /// <exception cref="NotSupportedException">The block mixes inter and intra prediction.</exception>
    private static void CheckInterIntra(ref Av1SymbolReader symbols, in Av1VideoSequence sequence, int block, int context)
    {
        ReadOnlySpan<ushort> probabilities = [0x6907, 0x6BCD, 0x761D];
        if ((sequence.Tools & Av1VideoTools.InterIntra) != 0 && block <= MaximumInterIntra && symbols.ReadBit(probabilities[context]) != 0)
        {
            throw new NotSupportedException("Managed AV1 video decoding does not implement inter-intra prediction.");
        }
    }
}
