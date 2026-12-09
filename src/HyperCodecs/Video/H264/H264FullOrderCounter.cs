// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Works out the picture order counts of frames and fields (clause 8.2.1 of ITU-T H.264).</summary>
[DebuggerDisplay("H264FullOrderCounter: most significant bits {_previousMostSignificantBits}, frame number offset {_previousFrameNumberOffset}")]
internal sealed class H264FullOrderCounter
{
    /// <summary>The picture order count type that sends the least significant bits of the count.</summary>
    private const int TypeLeastSignificantBits = 0;

    /// <summary>The picture order count type that follows a cycle of expected offsets.</summary>
    private const int TypeCycle = 1;

    /// <summary>The most significant bits of the count of the previous reference picture.</summary>
    private int _previousMostSignificantBits;

    /// <summary>The least significant bits of the count of the previous reference picture.</summary>
    private int _previousLeastSignificantBits;

    /// <summary>The frame number offset of the previous picture.</summary>
    private int _previousFrameNumberOffset;

    /// <summary>The frame number of the previous picture.</summary>
    private int _previousFrameNumber;

    /// <summary>The most significant bits of the count of the picture being decoded.</summary>
    private int _mostSignificantBits;

    /// <summary>The frame number offset of the picture being decoded.</summary>
    private int _frameNumberOffset;

    /// <summary>Forgets what the previous pictures were.</summary>
    internal void Reset()
    {
        _previousMostSignificantBits = 0;
        _previousLeastSignificantBits = 0;
        _previousFrameNumberOffset = 0;
        _previousFrameNumber = 0;
        _mostSignificantBits = 0;
        _frameNumberOffset = 0;
    }

    /// <summary>Works out the order counts of a picture.</summary>
    /// <param name="header">The header of the picture's first slice.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="structure">The structure of the picture.</param>
    /// <param name="top">Receives the order count of the top field; it is only meaningful for a frame or a top field.</param>
    /// <param name="bottom">Receives the order count of the bottom field; it is only meaningful for a frame or a bottom field.</param>
    internal void Compute(H264SliceHeader header, H264SequenceParameterSet sequenceParameterSet, H264FullStructure structure, out int top, out int bottom)
    {
        var settings = sequenceParameterSet.PictureOrderCount;
        var picture = header.Picture;
        if (settings.Type == TypeLeastSignificantBits)
        {
            if (header.IsInstantaneousDecodingRefresh)
            {
                _previousMostSignificantBits = 0;
                _previousLeastSignificantBits = 0;
            }

            _mostSignificantBits = MostSignificantBits(picture.PictureOrderCountLeastSignificantBits, settings.Log2MaxLeastSignificantBits);
            top = _mostSignificantBits + picture.PictureOrderCountLeastSignificantBits;
            bottom = structure == H264FullStructure.Frame ? top + picture.DeltaPictureOrderCountBottom : top;
            return;
        }

        _frameNumberOffset = FrameNumberOffset(header, sequenceParameterSet);
        var absoluteFrameNumber = _frameNumberOffset + picture.FrameNumber;
        var expected = settings.Type == TypeCycle ? ExpectedCount(header, settings, absoluteFrameNumber) : DoubledCount(header, absoluteFrameNumber);
        FromExpected(settings, picture, structure, expected, out top, out bottom);
    }

    /// <summary>Works out the order counts of a frame that the decoder invents to fill a gap in frame numbers.</summary>
    /// <param name="frameNumber">The frame number of the invented frame.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="top">Receives the order count of the top field.</param>
    /// <param name="bottom">Receives the order count of the bottom field.</param>
    internal void ComputeMissing(int frameNumber, H264SequenceParameterSet sequenceParameterSet, out int top, out int bottom)
    {
        var settings = sequenceParameterSet.PictureOrderCount;
        if (settings.Type == TypeLeastSignificantBits)
        {
            top = 0;
            bottom = 0;
            return;
        }

        _frameNumberOffset = _previousFrameNumber > frameNumber ? _previousFrameNumberOffset + (1 << sequenceParameterSet.Log2MaxFrameNumber) : _previousFrameNumberOffset;
        var fake = new H264PictureIdentifier(frameNumber, false, false, 0, 0, 0, 0, 0, 0, 0);
        var expected = settings.Type == TypeCycle ? ExpectedCount(settings, _frameNumberOffset + frameNumber, true) : (_frameNumberOffset + frameNumber) << 1;
        FromExpected(settings, fake, H264FullStructure.Frame, expected, out top, out bottom);
        _previousFrameNumberOffset = _frameNumberOffset;
        _previousFrameNumber = frameNumber;
    }

    /// <summary>Records a decoded picture, so the next picture's count builds on it.</summary>
    /// <param name="frameNumber">The frame number of the picture.</param>
    /// <param name="isReference">Whether the picture is a reference picture.</param>
    /// <param name="hadReset">Whether the picture reset the order counts with a memory management operation 5.</param>
    /// <param name="leastSignificantBits">The least significant bits to remember for count type 0: the picture's own, or its count after the reset.</param>
    internal void Finish(int frameNumber, bool isReference, bool hadReset, int leastSignificantBits)
    {
        if (isReference)
        {
            _previousMostSignificantBits = hadReset ? 0 : _mostSignificantBits;
            _previousLeastSignificantBits = leastSignificantBits;
        }

        _previousFrameNumberOffset = hadReset ? 0 : _frameNumberOffset;
        _previousFrameNumber = hadReset ? 0 : frameNumber;
    }

    /// <summary>Works out the count of a picture for count type 2, which doubles the frame number.</summary>
    /// <param name="header">The header of the picture.</param>
    /// <param name="absoluteFrameNumber">The frame number offset plus the frame number.</param>
    /// <returns>The count.</returns>
    private static int DoubledCount(H264SliceHeader header, int absoluteFrameNumber)
    {
        if (header.IsInstantaneousDecodingRefresh)
        {
            return 0;
        }

        return (absoluteFrameNumber << 1) - (header.NetworkAbstractionLayerReferenceIndicator == 0 ? 1 : 0);
    }

    /// <summary>Works out the count a picture is expected to have from the cycle of offsets of count type 1.</summary>
    /// <param name="header">The header of the picture.</param>
    /// <param name="settings">The settings of the sequence.</param>
    /// <param name="absoluteFrameNumber">The frame number offset plus the frame number.</param>
    /// <returns>The expected count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ExpectedCount(H264SliceHeader header, H264PictureOrderCountSettings settings, int absoluteFrameNumber) =>
        ExpectedCount(settings, absoluteFrameNumber, header.NetworkAbstractionLayerReferenceIndicator != 0);

    /// <summary>Works out the count a picture is expected to have from the cycle of offsets of count type 1.</summary>
    /// <param name="settings">The settings of the sequence.</param>
    /// <param name="absoluteFrameNumber">The frame number offset plus the frame number.</param>
    /// <param name="isReference">Whether the picture is a reference picture.</param>
    /// <returns>The expected count.</returns>
    private static int ExpectedCount(H264PictureOrderCountSettings settings, int absoluteFrameNumber, bool isReference)
    {
        var cycle = settings.OffsetForReferenceFrame.Length;
        var absolute = cycle != 0 ? absoluteFrameNumber : 0;
        if (!isReference && absolute > 0)
        {
            absolute--;
        }

        var expected = 0;
        if (absolute > 0)
        {
            var cycleCount = (absolute - 1) / cycle;
            var inCycle = (absolute - 1) % cycle;
            var perCycle = 0;
            foreach (var step in settings.OffsetForReferenceFrame)
            {
                perCycle += step;
            }

            expected = cycleCount * perCycle;
            for (var index = 0; index <= inCycle; index++)
            {
                expected += settings.OffsetForReferenceFrame[index];
            }
        }

        return isReference ? expected : expected + settings.OffsetForNonReference;
    }

    /// <summary>Turns the expected count into the counts of the fields of a picture.</summary>
    /// <param name="settings">The settings of the sequence.</param>
    /// <param name="picture">The identity of the picture.</param>
    /// <param name="structure">The structure of the picture.</param>
    /// <param name="expected">The expected count.</param>
    /// <param name="top">Receives the order count of the top field.</param>
    /// <param name="bottom">Receives the order count of the bottom field.</param>
    private static void FromExpected(H264PictureOrderCountSettings settings, in H264PictureIdentifier picture, H264FullStructure structure, int expected, out int top, out int bottom)
    {
        if (settings.Type != TypeCycle)
        {
            top = expected;
            bottom = expected;
            return;
        }

        if (structure == H264FullStructure.Frame)
        {
            top = expected + picture.DeltaPictureOrderCount0;
            bottom = top + settings.OffsetForTopToBottom + picture.DeltaPictureOrderCount1;
        }
        else
        {
            top = expected + picture.DeltaPictureOrderCount0;
            bottom = expected + settings.OffsetForTopToBottom + picture.DeltaPictureOrderCount0;
        }
    }

    /// <summary>Works out the most significant bits of a count of type 0.</summary>
    /// <param name="leastSignificantBits">The least significant bits of the picture.</param>
    /// <param name="log2MaxLeastSignificantBits">The log base 2 of the range of the least significant bits.</param>
    /// <returns>The most significant bits.</returns>
    private int MostSignificantBits(int leastSignificantBits, int log2MaxLeastSignificantBits)
    {
        var range = 1 << log2MaxLeastSignificantBits;
        var half = range >> 1;
        if (leastSignificantBits < _previousLeastSignificantBits && _previousLeastSignificantBits - leastSignificantBits >= half)
        {
            return _previousMostSignificantBits + range;
        }

        return leastSignificantBits > _previousLeastSignificantBits
            && leastSignificantBits - _previousLeastSignificantBits > half ? _previousMostSignificantBits - range : _previousMostSignificantBits;
    }

    /// <summary>Works out the frame number offset of a picture.</summary>
    /// <param name="header">The header of the picture.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The offset.</returns>
    private int FrameNumberOffset(H264SliceHeader header, H264SequenceParameterSet sequenceParameterSet)
    {
        if (header.IsInstantaneousDecodingRefresh)
        {
            return 0;
        }

        return _previousFrameNumber > header.Picture.FrameNumber ? _previousFrameNumberOffset + (1 << sequenceParameterSet.Log2MaxFrameNumber) : _previousFrameNumberOffset;
    }
}
