// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>Everything the decoding of one slice shares: the parameter sets, the picture it fills, its reference lists and the macroblock being decoded.</summary>
[DebuggerDisplay("H264FullSlice: slice {Number}, type {Header?.SliceType}")]
internal sealed class H264FullSlice
{
    /// <summary>The most entries a reference list has.</summary>
    internal const int MaximumReferences = 32;

    /// <summary>The number of reference lists.</summary>
    internal const int ListCount = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>Gets the sequence parameter set.</summary>
    internal H264SequenceParameterSet SequenceParameterSet { get => RequiredState.Value(field); private set; }

    /// <summary>Gets the picture parameter set.</summary>
    internal H264PictureParameterSet PictureParameterSet { get => RequiredState.Value(field); private set; }

    /// <summary>Gets the slice header.</summary>
    internal H264SliceHeader Header { get; } = new();

    /// <summary>Gets the level scale factors of the slice.</summary>
    internal H264FullScale Scale { get => RequiredState.Value(field); private set; }

    /// <summary>Gets the picture that holds the per-macroblock data of the coded picture the slice belongs to.</summary>
    internal H264FullPicture Picture { get => RequiredState.Value(field); private set; }

    /// <summary>Gets the frame whose samples the slice decodes.</summary>
    internal H264FullFrame Frame { get => RequiredState.Value(field); private set; }

    /// <summary>Gets the part of the frame the coded picture is.</summary>
    internal H264FullStructure Structure { get; private set; }

    /// <summary>Gets the number of the slice within the picture.</summary>
    internal int Number { get; private set; }

    /// <summary>Gets the macroblock being decoded.</summary>
    internal H264FullMacroblock Macroblock { get; } = new();

    /// <summary>Gets the scratch memory of the decoder.</summary>
    internal H264FullWork Work { get; } = new();

    /// <summary>Gets the entropy decoder of the slice.</summary>
    internal H264FullEntropy Entropy { get => RequiredState.Value(field); private set; }

    /// <summary>Gets the reference lists as the slice header sizes them: frames in a frame picture, fields in a field picture.</summary>
    internal H264FullReferenceListEntry[][] Lists { get; } = [CreateList(), CreateList()];

    /// <summary>Gets the lists a field macroblock of a macroblock pair uses: for each list and each parity of the macroblock, the fields of the frames of the list.</summary>
    internal H264FullReferenceListEntry[][][] FieldLists { get; } = [[CreateList(), CreateList()], [CreateList(), CreateList()]];

    /// <summary>Gets the number of entries in each reference list.</summary>
    internal int[] ListSizes { get; } = new int[ListCount];

    /// <summary>Gets the explicit weights of the slice, or <see langword="null"/> when it has none.</summary>
    internal H264WeightTable? Weights => Header.References.Weights;

    /// <summary>Gets or sets the picture order count of the top field of the current frame.</summary>
    internal int TopOrder { get; set; }

    /// <summary>Gets or sets the picture order count of the bottom field of the current frame.</summary>
    internal int BottomOrder { get; set; }

    /// <summary>Gets the width of the picture in macroblocks.</summary>
    internal int WidthMacroblocks => Picture.WidthMacroblocks;

    /// <summary>Gets a value indicating whether the picture is a frame of macroblock pairs.</summary>
    internal bool MacroblockAdaptiveFrameField => Picture.MacroblockAdaptiveFrameField;

    /// <summary>Gets a value indicating whether the picture is a field.</summary>
    internal bool FieldPicture => Structure != H264FullStructure.Frame;

    /// <summary>Gets the type of colour array.</summary>
    internal int ChromaArrayType => SequenceParameterSet.ChromaArrayType;

    /// <summary>Gets the width of the chroma of a macroblock in samples, or 0 when there is no chroma.</summary>
    internal int ChromaMacroblockWidth => ChromaArrayType == 0 ? 0 : H264Picture.LumaSize / SequenceParameterSet.ChromaWidthDivisor;

    /// <summary>Gets the height of the chroma of a macroblock in samples, or 0 when there is no chroma.</summary>
    internal int ChromaMacroblockHeight => ChromaArrayType == 0 ? 0 : H264Picture.LumaSize / SequenceParameterSet.ChromaHeightDivisor;

    /// <summary>Gets the number of colour planes coded like luma: 3 for 4:4:4 video, otherwise 1.</summary>
    internal int LumaLikePlanes => ChromaArrayType == Thrice ? Thrice : 1;

    /// <summary>Gets the colour plane a slice of separately coded colour planes decodes, otherwise 0.</summary>
    internal int ColourPlane => Header.Picture.ColourPlaneIdentifier;

    /// <summary>Gets or sets the quantiser of the previous macroblock in decoding order, which predicts the next.</summary>
    internal int Quantiser { get; set; }

    /// <summary>Gets or sets the switching quantiser of the slice, for SP and SI slices.</summary>
    internal int SwitchingQuantiser { get; set; }

    /// <summary>Gets or sets a value indicating whether the previous macroblock had a non-zero quantiser change, which CABAC uses to code the next.</summary>
    internal bool PreviousQuantiserChanged { get; set; }

    /// <summary>Gets a value indicating whether the slice is a B slice.</summary>
    internal bool IsBidirectional => Header.IsBidirectional;

    /// <summary>Gets a value indicating whether the slice has only intra macroblocks.</summary>
    internal bool IsIntraSlice => Header.IsIntra;

    /// <summary>Gets a value indicating whether the current macroblock refers to fields of frames: it is a field macroblock of a frame of macroblock pairs.</summary>
    internal bool UsesFieldLists => MacroblockAdaptiveFrameField && Macroblock.Field;

    /// <summary>Gets the picture order count of the current picture, or of the field the current macroblock belongs to.</summary>
    internal int CurrentOrder => OrderOfCurrentPicture();

    /// <summary>Gets the number of reference indices the current macroblock may use in a list.</summary>
    /// <param name="list">The reference list.</param>
    /// <returns>The count, which is twice the count of frames for a field macroblock of a frame.</returns>
    internal int ReferenceCount(int list) => UsesFieldLists ? ListSizes[list] << 1 : ListSizes[list];

    /// <summary>Gets the picture a reference index of the current macroblock refers to.</summary>
    /// <param name="list">The reference list.</param>
    /// <param name="index">The reference index.</param>
    /// <returns>The reference.</returns>
    internal H264FullReferenceListEntry ReferenceOf(int list, int index) => UsesFieldLists ? FieldLists[Macroblock.IsBottom ? 1 : 0][list][index] : Lists[list][index];

    /// <summary>Gets the bit depth of the samples of a colour plane.</summary>
    /// <param name="plane">The plane.</param>
    /// <returns>The bits.</returns>
    internal int BitDepth(int plane) => plane == 0 ? SequenceParameterSet.BitDepthLuma : SequenceParameterSet.BitDepthChroma;

    /// <summary>Gets the largest sample value of a colour plane.</summary>
    /// <param name="plane">The plane.</param>
    /// <returns>The value.</returns>
    internal int MaxSample(int plane) => (1 << BitDepth(plane)) - 1;

    /// <summary>Starts a slice.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="header">The slice header, which is copied.</param>
    /// <param name="scale">The level scale factors.</param>
    /// <param name="picture">The coded picture the slice belongs to.</param>
    /// <param name="frame">The frame the picture decodes into.</param>
    internal void Begin(
        H264SequenceParameterSet sequenceParameterSet,
        H264PictureParameterSet pictureParameterSet,
        H264SliceHeader header,
        H264FullScale scale,
        H264FullPicture picture,
        H264FullFrame frame)
    {
        SequenceParameterSet = sequenceParameterSet;
        PictureParameterSet = pictureParameterSet;
        Header.CopyFrom(header);
        Scale = scale;
        Picture = picture;
        Frame = frame;
        Structure = picture.Structure;
        Quantiser = pictureParameterSet.PictureInitialisationQuantiser + header.Tail.QuantiserDelta;
        SwitchingQuantiser = pictureParameterSet.PictureInitialisationSwitchingQuantiser + header.Tail.SwitchingQuantiserDelta;
        PreviousQuantiserChanged = false;
    }

    /// <summary>Sets the entropy decoder of a slice and its number.</summary>
    /// <param name="entropy">The entropy decoder, already positioned at the slice data.</param>
    /// <param name="number">The number of the slice within the picture.</param>
    internal void Attach(H264FullEntropy entropy, int number)
    {
        Entropy = entropy;
        Number = number;
    }

    /// <summary>Creates a reference list with every entry in place.</summary>
    /// <returns>The list.</returns>
    private static H264FullReferenceListEntry[] CreateList()
    {
        var list = new H264FullReferenceListEntry[MaximumReferences];
        for (var index = 0; index < list.Length; index++)
        {
            list[index] = new();
        }

        return list;
    }

    /// <summary>Works out the picture order count of the current picture, or of the field the current macroblock belongs to.</summary>
    /// <returns>The count.</returns>
    private int OrderOfCurrentPicture()
    {
        if (FieldPicture)
        {
            return Structure == H264FullStructure.Top ? TopOrder : BottomOrder;
        }

        if (UsesFieldLists)
        {
            return Macroblock.IsBottom ? BottomOrder : TopOrder;
        }

        return Math.Min(TopOrder, BottomOrder);
    }
}
