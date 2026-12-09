// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>A frame of the decoded picture buffer: the samples of a frame or of a pair of fields, and how the decoder marks and orders it.</summary>
[DebuggerDisplay("H264FullFrame: unique identifier {UniqueIdentifier}, frame number {FrameNumber}, order {TopOrder}/{BottomOrder}")]
internal sealed class H264FullFrame
{
    /// <summary>Gets the number of the luma and chroma planes.</summary>
    internal const int PlaneCount = 3;

    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The planes: luma, first chroma and second chroma, with the samples of each line next to each other.</summary>
    private readonly ushort[][] _planes = [[], [], []];

    /// <summary>The widths of the planes in samples.</summary>
    private readonly int[] _widths = new int[PlaneCount];

    /// <summary>The heights of the planes in lines of the frame.</summary>
    private readonly int[] _heights = new int[PlaneCount];

    /// <summary>Gets the pictures that carry the per-macroblock data of each colour plane: when the planes are coded separately each has its own, otherwise only the first is used.</summary>
    internal H264FullPicture[][] ColourPictures { get; } = [[new(), new(), new()], [new(), new(), new()], [new(), new(), new()]];

    /// <summary>Gets or sets the sequence parameter set the frame was decoded with.</summary>
    internal H264SequenceParameterSet? SequenceParameterSet { get; set; }

    /// <summary>Gets or sets the number that tells the frame apart from the ones that used its memory before.</summary>
    internal int UniqueIdentifier { get; set; }

    /// <summary>Gets or sets the frame number of the frame.</summary>
    internal int FrameNumber { get; set; }

    /// <summary>Gets or sets the frame number the frame has relative to the current frame, as 8.2.4.1 works it out.</summary>
    internal int FrameNumberWrap { get; set; }

    /// <summary>Gets or sets the long-term frame index, when a field or the frame is a long-term reference.</summary>
    internal int LongTermFrameIndex { get; set; }

    /// <summary>Gets or sets the picture order count of the top field.</summary>
    internal int TopOrder { get; set; }

    /// <summary>Gets or sets the picture order count of the bottom field.</summary>
    internal int BottomOrder { get; set; }

    /// <summary>Gets or sets how the top field is marked.</summary>
    internal H264FullReference TopReference { get; set; }

    /// <summary>Gets or sets how the bottom field is marked.</summary>
    internal H264FullReference BottomReference { get; set; }

    /// <summary>Gets or sets a value indicating whether the top field has been decoded.</summary>
    internal bool HasTop { get; set; }

    /// <summary>Gets or sets a value indicating whether the bottom field has been decoded.</summary>
    internal bool HasBottom { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame was made up for a gap in the frame numbers.</summary>
    internal bool NonExisting { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame was coded as a frame rather than as fields.</summary>
    internal bool CodedAsFrame { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame waits in the output queue and so cannot be reused.</summary>
    internal bool NeedsOutput { get; set; }

    /// <summary>Gets or sets when the frame is shown, in seconds.</summary>
    internal double Time { get; set; }

    /// <summary>Gets a value indicating whether any field is used for reference.</summary>
    internal bool IsReference => TopReference != H264FullReference.Unused || BottomReference != H264FullReference.Unused;

    /// <summary>Gets the picture order count of the frame: the lower of its fields' counts, or the one count of a frame with one field.</summary>
    internal int Order => HasTop && HasBottom ? Math.Min(TopOrder, BottomOrder) : SingleFieldOrder;

    /// <summary>Gets the picture order count of the one field a frame has.</summary>
    private int SingleFieldOrder => HasTop ? TopOrder : BottomOrder;

    /// <summary>Gets the pictures that carry the per-macroblock data of a frame as a frame and as its two fields, for a colour plane.</summary>
    /// <param name="colourPlane">The colour plane, or 0 when the planes are not coded separately.</param>
    /// <returns>The pictures.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal H264FullPicture[] PicturesOf(int colourPlane) => ColourPictures[colourPlane];

    /// <summary>Gets the samples of a plane.</summary>
    /// <param name="plane">0 for luma, 1 for first chroma, 2 for second chroma.</param>
    /// <returns>The samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ushort[] Plane(int plane) => _planes[plane];

    /// <summary>Gets the width of a plane.</summary>
    /// <param name="plane">0 for luma, 1 for first chroma, 2 for second chroma.</param>
    /// <returns>The width in samples, which is also the distance between lines.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int PlaneWidth(int plane) => _widths[plane];

    /// <summary>Gets the height of a plane.</summary>
    /// <param name="plane">0 for luma, 1 for first chroma, 2 for second chroma.</param>
    /// <returns>The height in lines.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int PlaneHeight(int plane) => _heights[plane];

    /// <summary>Gives the frame memory for a picture size and makes it ready to decode into.</summary>
    /// <param name="lumaWidth">The width of the luma plane in samples.</param>
    /// <param name="lumaHeight">The height of the luma plane in lines.</param>
    /// <param name="chromaWidth">The width of the chroma planes, or 0 for monochrome video.</param>
    /// <param name="chromaHeight">The height of the chroma planes, or 0 for monochrome video.</param>
    /// <param name="uniqueIdentifier">The new identity of the frame.</param>
    internal void Begin(int lumaWidth, int lumaHeight, int chromaWidth, int chromaHeight, int uniqueIdentifier)
    {
        SetPlane(0, lumaWidth, lumaHeight);
        SetPlane(1, chromaWidth, chromaHeight);
        SetPlane(Twice, chromaWidth, chromaHeight);
        UniqueIdentifier = uniqueIdentifier;
        FrameNumber = 0;
        FrameNumberWrap = 0;
        LongTermFrameIndex = 0;
        TopOrder = 0;
        BottomOrder = 0;
        TopReference = H264FullReference.Unused;
        BottomReference = H264FullReference.Unused;
        HasTop = false;
        HasBottom = false;
        NonExisting = false;
        CodedAsFrame = false;
        NeedsOutput = false;
    }

    /// <summary>Gets the marking of a field.</summary>
    /// <param name="structure">The field, or the frame for the marking both fields share.</param>
    /// <returns>The marking; for a frame, the marking that both fields have, or unused when they differ.</returns>
    internal H264FullReference ReferenceOf(H264FullStructure structure) => structure switch
    {
        H264FullStructure.Top => TopReference,
        H264FullStructure.Bottom => BottomReference,
        _ => TopReference == BottomReference ? TopReference : H264FullReference.Unused,
    };

    /// <summary>Marks a field, or both fields of the frame.</summary>
    /// <param name="structure">The field, or the frame for both.</param>
    /// <param name="reference">The marking.</param>
    internal void Mark(H264FullStructure structure, H264FullReference reference)
    {
        if (structure != H264FullStructure.Bottom)
        {
            TopReference = reference;
        }

        if (structure != H264FullStructure.Top)
        {
            BottomReference = reference;
        }
    }

    /// <summary>Sizes a plane.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="width">The width in samples.</param>
    /// <param name="height">The height in lines.</param>
    private void SetPlane(int plane, int width, int height)
    {
        _widths[plane] = width;
        _heights[plane] = height;
        var length = width * height;
        if (_planes[plane].Length != length)
        {
            _planes[plane] = new ushort[length];
        }
    }
}
