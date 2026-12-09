// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The settings of an H.265 picture parameter set the tests write.</summary>
internal sealed class H265TestPictureParameterSet
{
    /// <summary>The bits of the number of extra slice header bits.</summary>
    private const int ExtraBitsBits = 3;

    /// <summary>The bits of the extension flags after the first four.</summary>
    private const int ExtensionBits = 4;

    /// <summary>Gets or sets the picture parameter set number.</summary>
    internal int Identifier { get; set; }

    /// <summary>Gets or sets the sequence parameter set number.</summary>
    internal int SequenceIdentifier { get; set; }

    /// <summary>Gets or sets a value indicating whether dependent slice segments are on.</summary>
    internal bool DependentSlices { get; set; }

    /// <summary>Gets or sets a value indicating whether slices carry an output flag.</summary>
    internal bool OutputFlagPresent { get; set; }

    /// <summary>Gets or sets the number of extra slice header bits.</summary>
    internal int ExtraSliceBits { get; set; }

    /// <summary>Gets or sets a value indicating whether sign data hiding is on.</summary>
    internal bool SignHiding { get; set; }

    /// <summary>Gets or sets a value indicating whether slices may pick the CABAC initialisation.</summary>
    internal bool CabacInitialization { get; set; }

    /// <summary>Gets or sets the default length of list 0, less one.</summary>
    internal int ListZeroMinus1 { get; set; }

    /// <summary>Gets or sets the default length of list 1, less one.</summary>
    internal int ListOneMinus1 { get; set; }

    /// <summary>Gets or sets the initial quantiser less 26.</summary>
    internal int InitialQuantizerOffset { get; set; }

    /// <summary>Gets or sets a value indicating whether constrained intra prediction is on.</summary>
    internal bool ConstrainedIntra { get; set; }

    /// <summary>Gets or sets a value indicating whether transform skip is on.</summary>
    internal bool TransformSkip { get; set; }

    /// <summary>Gets or sets a value indicating whether the quantiser may change inside a picture.</summary>
    internal bool QuantizerDelta { get; set; }

    /// <summary>Gets or sets the depth of the quantisation groups.</summary>
    internal int QuantizerDepth { get; set; }

    /// <summary>Gets or sets a value indicating whether slices carry chroma quantiser offsets.</summary>
    internal bool SliceChromaOffsets { get; set; }

    /// <summary>Gets or sets a value indicating whether P slices carry prediction weights.</summary>
    internal bool WeightedPrediction { get; set; }

    /// <summary>Gets or sets a value indicating whether B slices carry prediction weights.</summary>
    internal bool WeightedBidirectional { get; set; }

    /// <summary>Gets or sets a value indicating whether transform and quantisation may be bypassed.</summary>
    internal bool TransformQuantizerBypass { get; set; }

    /// <summary>Gets or sets a value indicating whether tiles are on.</summary>
    internal bool Tiles { get; set; }

    /// <summary>Gets or sets a value indicating whether rows of coding tree blocks synchronise their entropy coding.</summary>
    internal bool EntropySync { get; set; }

    /// <summary>Gets or sets the number of tile columns.</summary>
    internal int TileColumns { get; set; } = 1;

    /// <summary>Gets or sets the number of tile rows.</summary>
    internal int TileRows { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether the tiles are evenly spaced.</summary>
    internal bool UniformTiles { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the loop filters cross tile edges.</summary>
    internal bool FilterAcrossTiles { get; set; }

    /// <summary>Gets or sets a value indicating whether the loop filters cross slice edges.</summary>
    internal bool FilterAcrossSlices { get; set; }

    /// <summary>Gets or sets a value indicating whether the deblocking settings are written.</summary>
    internal bool DeblockingControl { get; set; }

    /// <summary>Gets or sets a value indicating whether slices may override the deblocking settings.</summary>
    internal bool DeblockingOverride { get; set; }

    /// <summary>Gets or sets the width less one of each listed tile column.</summary>
    internal int TileWidthMinus1 { get; set; }

    /// <summary>Gets or sets a value indicating whether deblocking is off.</summary>
    internal bool DeblockingDisabled { get; set; }

    /// <summary>Gets or sets the scaling lists, or <see langword="null"/> for none.</summary>
    internal H265TestScalingLists? Scaling { get; set; }

    /// <summary>Gets or sets a value indicating whether slices may reorder the reference lists.</summary>
    internal bool ListsModification { get; set; }

    /// <summary>Gets or sets the parallel merge level less two.</summary>
    internal int ParallelMergeMinus2 { get; set; }

    /// <summary>Gets or sets a value indicating whether slice headers have an extension.</summary>
    internal bool SliceHeaderExtension { get; set; }

    /// <summary>Gets or sets a value indicating whether the extension flags are written.</summary>
    internal bool Extension { get; set; }

    /// <summary>Gets or sets a value indicating whether the range extension is written.</summary>
    internal bool RangeExtension { get; set; }

    /// <summary>Gets or sets a value indicating whether the multilayer extension flag is set.</summary>
    internal bool MultilayerExtension { get; set; }

    /// <summary>Gets or sets a value indicating whether the 3D extension flag is set.</summary>
    internal bool Extension3d { get; set; }

    /// <summary>Gets or sets a value indicating whether the screen content extension flag is set.</summary>
    internal bool ScreenContentExtension { get; set; }

    /// <summary>Gets or sets a value indicating whether the cross component prediction flag is set.</summary>
    internal bool CrossComponent { get; set; }

    /// <summary>Gets or sets the number of entries of the chroma quantiser offset list, or 0 for none.</summary>
    internal int OffsetListLength { get; set; }

    /// <summary>Writes the set, without its NAL unit header.</summary>
    /// <returns>The payload with its trailing bits.</returns>
    internal byte[] Build()
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb((uint)Identifier);
        bits.WriteUnsignedExponentialGolomb((uint)SequenceIdentifier);
        bits.WriteFlag(DependentSlices);
        bits.WriteFlag(OutputFlagPresent);
        bits.WriteBits((uint)ExtraSliceBits, ExtraBitsBits);
        bits.WriteFlag(SignHiding);
        bits.WriteFlag(CabacInitialization);
        bits.WriteUnsignedExponentialGolomb((uint)ListZeroMinus1);
        bits.WriteUnsignedExponentialGolomb((uint)ListOneMinus1);
        bits.WriteSignedExponentialGolomb(InitialQuantizerOffset);
        bits.WriteFlag(ConstrainedIntra);
        bits.WriteFlag(TransformSkip);
        WriteQuantization(bits);
        bits.WriteFlag(TransformQuantizerBypass);
        WriteTiles(bits);
        bits.WriteFlag(FilterAcrossSlices);
        WriteDeblocking(bits);
        bits.WriteFlag(Scaling is not null);
        Scaling?.Write(bits);
        bits.WriteFlag(ListsModification);
        bits.WriteUnsignedExponentialGolomb((uint)ParallelMergeMinus2);
        bits.WriteFlag(SliceHeaderExtension);
        WriteExtension(bits);
        return bits.FinishWithStopBit();
    }

    /// <summary>Writes the quantiser settings and the weighted prediction flags.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteQuantization(H264BitWriter bits)
    {
        bits.WriteFlag(QuantizerDelta);
        if (QuantizerDelta)
        {
            bits.WriteUnsignedExponentialGolomb((uint)QuantizerDepth);
        }

        bits.WriteSignedExponentialGolomb(0);
        bits.WriteSignedExponentialGolomb(0);
        bits.WriteFlag(SliceChromaOffsets);
        bits.WriteFlag(WeightedPrediction);
        bits.WriteFlag(WeightedBidirectional);
    }

    /// <summary>Writes the tile settings.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteTiles(H264BitWriter bits)
    {
        bits.WriteFlag(Tiles);
        bits.WriteFlag(EntropySync);
        if (!Tiles)
        {
            return;
        }

        bits.WriteUnsignedExponentialGolomb((uint)(TileColumns - 1));
        bits.WriteUnsignedExponentialGolomb((uint)(TileRows - 1));
        bits.WriteFlag(UniformTiles);
        if (!UniformTiles)
        {
            for (var index = 1; index < TileColumns; index++)
            {
                bits.WriteUnsignedExponentialGolomb((uint)TileWidthMinus1);
            }

            for (var index = 1; index < TileRows; index++)
            {
                bits.WriteUnsignedExponentialGolomb(0);
            }
        }

        bits.WriteFlag(FilterAcrossTiles);
    }

    /// <summary>Writes the deblocking settings.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteDeblocking(H264BitWriter bits)
    {
        bits.WriteFlag(DeblockingControl);
        if (!DeblockingControl)
        {
            return;
        }

        bits.WriteFlag(DeblockingOverride);
        bits.WriteFlag(DeblockingDisabled);
        if (DeblockingDisabled)
        {
            return;
        }

        bits.WriteSignedExponentialGolomb(0);
        bits.WriteSignedExponentialGolomb(0);
    }

    /// <summary>Writes the extension flags and the range extension.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteExtension(H264BitWriter bits)
    {
        bits.WriteFlag(Extension);
        if (!Extension)
        {
            return;
        }

        bits.WriteFlag(RangeExtension);
        bits.WriteFlag(MultilayerExtension);
        bits.WriteFlag(Extension3d);
        bits.WriteFlag(ScreenContentExtension);
        bits.WriteBits(0, ExtensionBits);
        if (!RangeExtension)
        {
            return;
        }

        if (TransformSkip)
        {
            bits.WriteUnsignedExponentialGolomb(1);
        }

        bits.WriteFlag(CrossComponent);
        bits.WriteFlag(OffsetListLength > 0);
        WriteOffsetList(bits);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
    }

    /// <summary>Writes the chroma quantiser offset list.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteOffsetList(H264BitWriter bits)
    {
        if (OffsetListLength == 0)
        {
            return;
        }

        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb((uint)(OffsetListLength - 1));
        for (var index = 0; index < OffsetListLength; index++)
        {
            bits.WriteSignedExponentialGolomb(1);
            bits.WriteSignedExponentialGolomb(-1);
        }
    }
}
