// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Builds a slice of the full engine with a reference frame whose motion is known, without decoding a stream.</summary>
internal static class H264FullSliceFixture
{
    /// <summary>The width of the pictures in macroblocks.</summary>
    internal const int WidthMacroblocks = 2;

    /// <summary>The height of a frame in macroblocks.</summary>
    internal const int FrameRows = 4;

    /// <summary>The number of luma rows in a macroblock.</summary>
    private const int MacroblockSize = 16;

    /// <summary>The number of chroma rows in a macroblock.</summary>
    private const int ChromaSize = 8;

    /// <summary>The number of motion vector values of one macroblock in each list.</summary>
    private const int VectorsPerMacroblock = 32;

    /// <summary>The number of fields in a frame.</summary>
    private const int FieldCount = 2;

    /// <summary>The picture order count of the bottom field of the reference frame when the top field is meant to be closer.</summary>
    private const int FarOrder = 100;

    /// <summary>The picture order count of both fields of the current picture when the top field of the reference is meant to be closer.</summary>
    private const int CurrentOrder = 10;

    /// <summary>Makes a sequence parameter set of an interlaced stream, or of a progressive one.</summary>
    /// <param name="interlaced">Whether the stream has field or macroblock pair coded pictures.</param>
    /// <param name="mbaff">Whether frames code their macroblocks in pairs that may be field or frame coded.</param>
    /// <returns>The sequence parameter set.</returns>
    internal static H264SequenceParameterSet Sequence(bool interlaced, bool mbaff) =>
        H264SequenceParameterSetReader.Read(new H264TestSequenceParameterSet { FrameMacroblocksOnly = !interlaced, MacroblockAdaptiveFrameField = mbaff }.BuildPayload());

    /// <summary>Makes a frame whose three pictures have been started.</summary>
    /// <param name="identifier">The unique identity of the frame.</param>
    /// <param name="codedAsFrame">Whether the frame was coded as a frame rather than as fields.</param>
    /// <param name="mbaff">Whether the frame picture holds macroblock pairs.</param>
    /// <param name="width">The width in macroblocks.</param>
    /// <param name="rows">The height of the frame in macroblocks.</param>
    /// <returns>The frame.</returns>
    internal static H264FullFrame NewFrame(int identifier, bool codedAsFrame, bool mbaff, int width = WidthMacroblocks, int rows = FrameRows)
    {
        var frame = new H264FullFrame();
        frame.Begin(width * MacroblockSize, rows * MacroblockSize, width * ChromaSize, rows * ChromaSize, identifier);
        frame.CodedAsFrame = codedAsFrame;
        var pictures = frame.PicturesOf(0);
        pictures[(int)H264FullStructure.Frame].Begin(width, rows, H264FullStructure.Frame, mbaff);
        pictures[(int)H264FullStructure.Top].Begin(width, rows / FieldCount, H264FullStructure.Top, false);
        pictures[(int)H264FullStructure.Bottom].Begin(width, rows / FieldCount, H264FullStructure.Bottom, false);
        return frame;
    }

    /// <summary>Makes every macroblock of a frame an inter macroblock that predicts from list 0, with a vector that names the macroblock.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="referencePicture">The identity of the picture every block refers to, as the full engine stores it.</param>
    internal static void FillMotion(H264FullFrame frame, int referencePicture)
    {
        foreach (var picture in frame.PicturesOf(0))
        {
            for (var address = 0; address < picture.Count; address++)
            {
                picture.Kind[address] = H264FullKind.Inter;
                for (var value = 0; value < VectorsPerMacroblock; value++)
                {
                    picture.Vectors[0][(address * VectorsPerMacroblock) + value] = (short)address;
                }
            }

            Array.Fill(picture.ReferenceIndices[0], (sbyte)0);
            Array.Fill(picture.ReferencePictures[0], referencePicture);
        }
    }

    /// <summary>Makes every macroblock of a frame a pair that is field coded.</summary>
    /// <param name="frame">The frame.</param>
    internal static void MakePairsField(H264FullFrame frame) => Array.Fill(frame.PicturesOf(0)[(int)H264FullStructure.Frame].FieldMacroblock, true);

    /// <summary>Sets the picture order counts so that the top field of the reference frame is the closer one to the current picture.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="reference">The reference frame.</param>
    internal static void MakeTopFieldCloser(H264FullSlice slice, H264FullFrame reference)
    {
        reference.TopOrder = 0;
        reference.BottomOrder = FarOrder;
        slice.TopOrder = CurrentOrder;
        slice.BottomOrder = CurrentOrder;
    }

    /// <summary>Makes a slice of a picture of the current frame.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="current">The frame being decoded.</param>
    /// <param name="structure">The picture the slice belongs to.</param>
    /// <param name="bidirectional">Whether the slice is a B slice.</param>
    /// <returns>The slice.</returns>
    internal static H264FullSlice NewSlice(H264SequenceParameterSet sequenceParameterSet, H264FullFrame current, H264FullStructure structure, bool bidirectional)
    {
        var pictureParameterSet = H264PictureParameterSetReader.Read(new H264TestPictureParameterSet().BuildPayload(), sequenceParameterSet);
        var slice = new H264FullSlice();
        slice.Begin(
            sequenceParameterSet,
            pictureParameterSet,
            new() { SliceType = bidirectional ? H264SliceHeader.B : H264SliceHeader.P },
            new(pictureParameterSet.Scaling),
            current.PicturesOf(0)[(int)structure],
            current);
        return slice;
    }

    /// <summary>Fills a reference list, and the lists a field coded macroblock of a pair uses.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The list, 0 or 1.</param>
    /// <param name="structure">The part of each frame the entries are.</param>
    /// <param name="frames">The frames, in order; a null frame is a missing picture.</param>
    internal static void SetList(H264FullSlice slice, int list, H264FullStructure structure, params H264FullFrame?[] frames)
    {
        slice.ListSizes[list] = frames.Length;
        for (var index = 0; index < frames.Length; index++)
        {
            slice.Lists[list][index].Set(frames[index], structure, false);
            slice.FieldLists[0][list][index << 1].Set(frames[index], H264FullStructure.Top, false);
            slice.FieldLists[0][list][(index << 1) + 1].Set(frames[index], H264FullStructure.Bottom, false);
            slice.FieldLists[1][list][index << 1].Set(frames[index], H264FullStructure.Bottom, false);
            slice.FieldLists[1][list][(index << 1) + 1].Set(frames[index], H264FullStructure.Top, false);
        }
    }
}
