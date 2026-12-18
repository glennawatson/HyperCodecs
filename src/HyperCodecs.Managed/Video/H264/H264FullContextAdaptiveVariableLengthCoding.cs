// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the syntax elements of the macroblock layer coded with variable length codes (clause 9.1 and 9.2 of ITU-T H.264).</summary>
[DebuggerDisplay("H264FullContextAdaptiveVariableLengthCoding: bit {Bits.Position}")]
internal sealed class H264FullContextAdaptiveVariableLengthCoding : H264FullEntropy
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The bits of rem_intra4x4_pred_mode.</summary>
    private const int RemainingModeBits = 3;

    /// <summary>The marker of a 2x2 block of chroma average levels.</summary>
    private const int ChromaAverageMarker420 = -1;

    /// <summary>The marker of a 2x4 block of chroma average levels.</summary>
    private const int ChromaAverageMarker422 = -2;

    /// <summary>The width in 4x4 blocks of a chroma block grid.</summary>
    private const int ChromaBlocksAcross = 2;

    /// <summary>The count a neighbour that is an I_PCM macroblock has.</summary>
    private const int PulseCodeModulationCount = 16;

    /// <summary>The 4x4 blocks across a luma-like macroblock.</summary>
    private const int BlocksAcross = 4;

    /// <summary>The largest macroblock type of a slice, which keeps a damaged code from indexing past the tables.</summary>
    private const int MaxMacroblockType = 48;

    /// <summary>The largest sub-macroblock type.</summary>
    private const int MaxSubMacroblockType = 12;

    /// <summary>The largest intra chroma prediction mode.</summary>
    private const int MaxChromaMode = 3;

    /// <summary>The partition that carries the residual of intra macroblocks, when slice data is partitioned.</summary>
    private H264FullBits? _intraResidual;

    /// <summary>The partition that carries the residual of inter macroblocks, when slice data is partitioned.</summary>
    private H264FullBits? _interResidual;

    /// <summary>Gets the bits of the slice data, or of partition A when the slice data is partitioned.</summary>
    internal H264FullBits Bits { get; } = new();

    /// <summary>Gets a value indicating whether the slice data is split into partitions.</summary>
    internal bool IsPartitioned { get; private set; }

    /// <inheritdoc/>
    internal override bool IsContextAdaptiveBinaryArithmeticCoding => false;

    /// <inheritdoc/>
    internal override bool IsOverrun => Bits.IsOverrun;

    /// <summary>Sets the partitions that carry residuals.</summary>
    /// <param name="intraResidual">Partition B, or <see langword="null"/> when it was not received.</param>
    /// <param name="interResidual">Partition C, or <see langword="null"/> when it was not received.</param>
    internal void SetPartitions(H264FullBits? intraResidual, H264FullBits? interResidual)
    {
        _intraResidual = intraResidual;
        _interResidual = interResidual;
        IsPartitioned = true;
    }

    /// <summary>Makes the slice data a single stream again.</summary>
    internal void ClearPartitions()
    {
        _intraResidual = null;
        _interResidual = null;
        IsPartitioned = false;
    }

    /// <inheritdoc/>
    internal override int ReadMacroblockType(H264FullSlice slice) => Math.Min((int)Bits.ReadUnsignedExponentialGolomb(), MaxMacroblockType + 1);

    /// <inheritdoc/>
    internal override int ReadSubMacroblockType(H264FullSlice slice) => Math.Min((int)Bits.ReadUnsignedExponentialGolomb(), MaxSubMacroblockType + 1);

    /// <inheritdoc/>
    internal override bool ReadTransform8x8Flag(H264FullSlice slice) => ReadFlag();

    /// <inheritdoc/>
    internal override int ReadIntraMode(H264FullSlice slice) => Bits.ReadBit() != 0 ? -1 : (int)Bits.ReadBits(RemainingModeBits);

    /// <inheritdoc/>
    internal override int ReadIntraChromaMode(H264FullSlice slice) => Math.Min((int)Bits.ReadUnsignedExponentialGolomb(), MaxChromaMode + 1);

    /// <inheritdoc/>
    internal override int ReadReferenceIndex(H264FullSlice slice, int list, int x, int y, int maximum) => Bits.ReadTruncatedExponentialGolomb(maximum);

    /// <inheritdoc/>
    internal override int ReadMotionVectorDifference(H264FullSlice slice, int list, int x, int y, int component) => Bits.ReadSignedExponentialGolomb();

    /// <inheritdoc/>
    internal override int ReadCodedBlockPattern(H264FullSlice slice, bool isIntra)
    {
        var code = (int)Bits.ReadUnsignedExponentialGolomb();
        if (slice.ChromaArrayType is 1 or Twice)
        {
            return code > H264CodedBlockPattern.MaxCodeNumber ? -1 : H264CodedBlockPattern.Lookup(code, isIntra);
        }

        return code > H264CodedBlockPattern.LumaMask ? -1 : H264CodedBlockPattern.LookupLumaOnly(code, isIntra);
    }

    /// <inheritdoc/>
    internal override int ReadQuantiserDelta(H264FullSlice slice) => Bits.ReadSignedExponentialGolomb();

    /// <inheritdoc/>
    internal override int ReadResidualBlock(H264FullSlice slice, int category, int plane, int x, int y, Span<int> levels)
    {
        var bits = Bits;
        if (IsPartitioned)
        {
            bits = slice.Macroblock.Kind.IsIntra() ? _intraResidual : _interResidual;
        }

        if (bits is null)
        {
            levels.Clear();
            return 0;
        }

        var predicted = PredictCount(slice, category, plane, x, y);
        var reader = new MostSignificantBitReader(bits.Data.AsSpan(0, bits.ByteLength));
        reader.Seek(bits.Position);
        var count = H264ContextAdaptiveVariableLengthCoding.Read(ref reader, predicted, levels.Length, levels);
        bits.Position = reader.BitPosition;
        if (reader.IsOverrun)
        {
            throw new InvalidDataException("An H.264 slice is cut short.");
        }

        return count;
    }

    /// <inheritdoc/>
    internal override void ReadPulseCodeModulationSamples(H264FullSlice slice)
    {
        // The samples of an I_PCM macroblock are category 3 syntax, so partitioned data carries them in partition B.
        var bits = IsPartitioned ? _intraResidual : Bits;
        var samples = slice.Macroblock.PulseCodeModulationSamples;
        var luma = slice.SequenceParameterSet.BitDepthLuma;
        var chroma = slice.SequenceParameterSet.BitDepthChroma;
        var chromaSamples = Twice * slice.ChromaMacroblockWidth * slice.ChromaMacroblockHeight;
        if (bits is null)
        {
            Array.Fill(samples, (ushort)(1 << (luma - 1)), 0, H264FullMacroblock.PlaneSamples);
            Array.Fill(samples, (ushort)(1 << (chroma - 1)), H264FullMacroblock.PlaneSamples, chromaSamples);
            return;
        }

        bits.Align();
        for (var index = 0; index < H264FullMacroblock.PlaneSamples; index++)
        {
            samples[index] = (ushort)bits.ReadBits(luma);
        }

        for (var index = 0; index < chromaSamples; index++)
        {
            samples[H264FullMacroblock.PlaneSamples + index] = (ushort)bits.ReadBits(chroma);
        }

        if (bits.IsOverrun)
        {
            throw new InvalidDataException("An H.264 slice is cut short.");
        }
    }

    /// <summary>Works out the predicted number of non-zero coefficients, nC, that picks the coeff_token table of a block (clause 9.2.1).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="category">The block category.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="x">The column of the block's first sample.</param>
    /// <param name="y">The row of the block's first sample.</param>
    /// <returns>The prediction, or -1 or -2 for a block of chroma average levels.</returns>
    private static int PredictCount(H264FullSlice slice, int category, int plane, int x, int y)
    {
        if (category == H264FullCategory.ChromaAverage)
        {
            return slice.ChromaArrayType == 1 ? ChromaAverageMarker420 : ChromaAverageMarker422;
        }

        var isChromaGrid = category == H264FullCategory.ChromaDetail;
        var width = isChromaGrid ? slice.ChromaMacroblockWidth : H264Picture.LumaSize;
        var height = isChromaGrid ? slice.ChromaMacroblockHeight : H264Picture.LumaSize;
        var left = H264FullNeighbours.Locate(slice, x - 1, y, width, height);
        var above = H264FullNeighbours.Locate(slice, x, y - 1, width, height);
        var leftAvailable = left.IsAvailable;
        var aboveAvailable = above.IsAvailable;
        var leftCount = leftAvailable ? CountAt(slice, left, plane, isChromaGrid) : 0;
        var aboveCount = aboveAvailable ? CountAt(slice, above, plane, isChromaGrid) : 0;
        if (leftAvailable && aboveAvailable)
        {
            return (leftCount + aboveCount + 1) >> 1;
        }

        return leftAvailable ? leftCount : aboveCount;
    }

    /// <summary>Gets the number of non-zero coefficients a neighbouring block has.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="location">The neighbouring location.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="isChromaGrid">Whether the block grid is the 2 wide one of chroma blocks.</param>
    /// <returns>The count.</returns>
    private static int CountAt(H264FullSlice slice, H264FullLocation location, int plane, bool isChromaGrid)
    {
        var kind = slice.Picture.Kind[location.Address];
        if (kind == H264FullKind.PulseCodeModulation)
        {
            return PulseCodeModulationCount;
        }

        var column = location.X >> 2;
        var blocksAcross = isChromaGrid ? ChromaBlocksAcross : BlocksAcross;
        var index = (location.Address * H264FullPicture.CountsPerMacroblock) + (plane * H264FullPicture.BlocksPerMacroblock) + ((location.Y >> 2) * blocksAcross) + column;
        return slice.Picture.TotalCoefficients[index];
    }

    /// <summary>Reads a one bit flag.</summary>
    /// <returns>Whether the bit is set.</returns>
    private bool ReadFlag() => Bits.ReadBit() != 0;
}
