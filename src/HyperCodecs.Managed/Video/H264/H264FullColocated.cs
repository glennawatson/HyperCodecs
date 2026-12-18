// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The co-located partition of a direct predicted block (clause 8.4.1.2.1 of ITU-T H.264).</summary>
/// <param name="Reference">The reference index of the co-located partition, or -1 when it is intra coded or has no motion.</param>
/// <param name="X">The horizontal motion vector component.</param>
/// <param name="Y">The vertical motion vector component.</param>
/// <param name="Scale">How the vertical component relates to the current macroblock: 0 for the same units, 1 for frame to field, 2 for field to frame.</param>
/// <param name="ReferencePicture">The identity of the picture the co-located partition refers to.</param>
internal readonly record struct H264FullColocated(int Reference, int X, int Y, int Scale, int ReferencePicture)
{
    /// <summary>The scale of a co-located macroblock with the same structure as the current one.</summary>
    internal const int OneToOne = 0;

    /// <summary>The scale of a frame co-located macroblock for a field macroblock.</summary>
    internal const int FrameToField = 1;

    /// <summary>The scale of a field co-located macroblock for a frame macroblock.</summary>
    internal const int FieldToFrame = 2;

    /// <summary>The number of fields in a frame.</summary>
    private const int FieldCount = 2;

    /// <summary>The rows of luma in half a macroblock, which is also the height of an 8x8 block.</summary>
    private const int HalfMacroblockRows = 8;

    /// <summary>The rows of luma in a quarter of a macroblock.</summary>
    private const int QuarterMacroblockRows = 4;

    /// <summary>Gets the co-located partition that has no motion.</summary>
    internal static H264FullColocated Still => new(-1, 0, 0, OneToOne, -1);

    /// <summary>Finds the co-located partition of a luma location of the current macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="lumaX">The column of the location in the macroblock.</param>
    /// <param name="lumaY">The row of the location in the macroblock.</param>
    /// <returns>The co-located partition.</returns>
    internal static H264FullColocated Find(H264FullSlice slice, int lumaX, int lumaY)
    {
        var first = slice.Lists[1][0];
        if (first.Frame is not { } frame)
        {
            return Still;
        }

        var picture = PictureOf(slice, first, frame);
        if (picture.WidthMacroblocks != slice.WidthMacroblocks)
        {
            return Still;
        }

        var place = Map(slice, picture, lumaY);
        if (place.Address < 0 || place.Address >= picture.Count || !picture.Kind[place.Address].IsInter())
        {
            return Still;
        }

        var slot = (place.Address * H264FullPicture.QuartersPerMacroblock) + ((place.Row >> 3) << 1) + (lumaX >> 3);
        var list = picture.ReferenceIndices[0][slot] >= 0 ? 0 : 1;
        var reference = picture.ReferenceIndices[list][slot];
        if (reference < 0)
        {
            return Still;
        }

        var block = ((place.Row >> 2) * H264FullTables.BlocksAcross) + (lumaX >> 2);
        var index = (place.Address * H264FullPicture.VectorsPerMacroblock) + (block << 1);
        return new(reference, picture.Vectors[list][index], picture.Vectors[list][index + 1], place.Scale, picture.ReferencePictures[list][slot]);
    }

    /// <summary>Picks the picture that holds the co-located macroblock (Table 8-6).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="first">The first picture of list 1.</param>
    /// <param name="frame">The frame of that picture.</param>
    /// <returns>The co-located picture.</returns>
    private static H264FullPicture PictureOf(H264FullSlice slice, H264FullReferenceListEntry first, H264FullFrame frame)
    {
        var pictures = frame.PicturesOf(slice.SequenceParameterSet.SeparateColourPlanes ? slice.ColourPlane : 0);
        if (frame.CodedAsFrame)
        {
            return pictures[(int)H264FullStructure.Frame];
        }

        if (slice.FieldPicture)
        {
            return pictures[(int)first.Structure];
        }

        if (slice.UsesFieldLists)
        {
            return pictures[slice.Macroblock.IsBottom ? (int)H264FullStructure.Bottom : (int)H264FullStructure.Top];
        }

        return pictures[IsTopFieldCloser(slice, frame) ? (int)H264FullStructure.Top : (int)H264FullStructure.Bottom];
    }

    /// <summary>Checks whether the top field of a frame is closer in output order to the current frame than its bottom field.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>Whether the top field is closer.</returns>
    private static bool IsTopFieldCloser(H264FullSlice slice, H264FullFrame frame)
    {
        var current = Math.Min(slice.TopOrder, slice.BottomOrder);
        return Math.Abs(frame.TopOrder - current) < Math.Abs(frame.BottomOrder - current);
    }

    /// <summary>Works out the macroblock address and row of the co-located partition (Table 8-8).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="picture">The co-located picture.</param>
    /// <param name="lumaY">The row of the location.</param>
    /// <returns>Where the co-located partition lies.</returns>
    private static H264FullColocatedPlace Map(H264FullSlice slice, H264FullPicture picture, int lumaY)
    {
        var current = slice.Macroblock.Address;
        if (slice.FieldPicture)
        {
            return MapFromField(slice, picture, lumaY);
        }

        if (slice.MacroblockAdaptiveFrameField)
        {
            return MapFromPair(slice, picture, lumaY);
        }

        if (picture.Structure == H264FullStructure.Frame)
        {
            return new(current, lumaY, OneToOne);
        }

        var width = slice.WidthMacroblocks;
        return new((width * (current / (FieldCount * width))) + (current % width), (HalfMacroblockRows * ((current / width) % FieldCount)) + (QuarterMacroblockRows * (lumaY >> 3)), FieldToFrame);
    }

    /// <summary>Works out the co-located macroblock for a macroblock of a field picture.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="picture">The co-located picture.</param>
    /// <param name="lumaY">The row of the location.</param>
    /// <returns>Where the co-located partition lies.</returns>
    private static H264FullColocatedPlace MapFromField(H264FullSlice slice, H264FullPicture picture, int lumaY)
    {
        var current = slice.Macroblock.Address;
        var width = slice.WidthMacroblocks;
        var half = lumaY >> 3;
        if (picture.Structure != H264FullStructure.Frame)
        {
            return new(current, lumaY, OneToOne);
        }

        var row = (FieldCount * lumaY) % H264FullTables.MacroblockSize;
        if (!picture.MacroblockAdaptiveFrameField)
        {
            return new((FieldCount * width * (current / width)) + (current % width) + (width * half), row, FrameToField);
        }

        var pair = FieldCount * current;
        if (picture.FieldMacroblock[pair])
        {
            return new(pair + (slice.Structure == H264FullStructure.Bottom ? 1 : 0), lumaY, OneToOne);
        }

        return new(pair + half, row, FrameToField);
    }

    /// <summary>Works out the co-located macroblock for a macroblock of a frame of macroblock pairs.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="picture">The co-located picture.</param>
    /// <param name="lumaY">The row of the location.</param>
    /// <returns>Where the co-located partition lies.</returns>
    private static H264FullColocatedPlace MapFromPair(H264FullSlice slice, H264FullPicture picture, int lumaY)
    {
        var macroblock = slice.Macroblock;
        var current = macroblock.Address;
        var half = lumaY >> 3;
        if (picture.Structure != H264FullStructure.Frame)
        {
            var row = macroblock.Field ? lumaY : (HalfMacroblockRows * (current & 1)) + (QuarterMacroblockRows * half);
            return new(current >> 1, row, macroblock.Field ? OneToOne : FieldToFrame);
        }

        var collocatedField = picture.FieldMacroblock[current];
        if (!macroblock.Field && collocatedField)
        {
            var topFirst = IsTopFieldCloser(slice, RequiredState.Value(slice.Lists[1][0].Frame));
            return new((current & ~1) + (topFirst ? 0 : 1), (HalfMacroblockRows * (current & 1)) + (QuarterMacroblockRows * half), FieldToFrame);
        }

        return macroblock.Field && !collocatedField
            ? new((current & ~1) + half, (FieldCount * lumaY) % H264FullTables.MacroblockSize, FrameToField)
            : new(current, lumaY, OneToOne);
    }
}
