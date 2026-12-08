// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>Works out the picture order count of frames (clause 8.2.1 of ITU-T H.264), keeping what it needs from the picture before. Frames only.</summary>
[DebuggerDisplay("H264PictureOrderCountState: most significant bits {_previousMostSignificantBits}, frame offset {_previousFrameNumberOffset}")]
internal sealed class H264PictureOrderCountState
{
    /// <summary>The picture order count type that sends the least significant bits.</summary>
    private const int TypeLeastSignificantBits = 0;

    /// <summary>The picture order count type that follows a cycle of offsets.</summary>
    private const int TypeCycle = 1;

    /// <summary>The prediction of the picture order count of a picture that is not a reference, relative to the frame number, for type 2.</summary>
    private const int NonReferenceAdjust = 1;

    /// <summary>The most significant part of the picture order count of the reference picture before.</summary>
    private int _previousMostSignificantBits;

    /// <summary>The least significant part of the picture order count of the reference picture before.</summary>
    private int _previousLeastSignificantBits;

    /// <summary>The frame number offset of the picture before.</summary>
    private int _previousFrameNumberOffset;

    /// <summary>The frame number of the picture before.</summary>
    private int _previousFrameNumber;

    /// <summary>The count of the top field of the frame before, once a memory reset has made the smaller of its two counts 0.</summary>
    private int _topAfterReset;

    /// <summary>Forgets what the pictures before gave.</summary>
    internal void Reset()
    {
        _previousMostSignificantBits = 0;
        _previousLeastSignificantBits = 0;
        _previousFrameNumberOffset = 0;
        _previousFrameNumber = 0;
        _topAfterReset = 0;
    }

    /// <summary>Makes the next picture count from the frame just given a count, as after a memory reset: the frame is the first of a new sequence with the count 0 (clause 8.2.1).</summary>
    internal void ResetAfterMemoryClear()
    {
        _previousMostSignificantBits = 0;
        _previousLeastSignificantBits = _topAfterReset;
        _previousFrameNumberOffset = 0;
        _previousFrameNumber = 0;
    }

    /// <summary>Works out the picture order count of a frame and remembers what the next picture needs.</summary>
    /// <param name="header">The header of the frame's first slice.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The frame's picture order count: the smaller of its top and bottom field counts.</returns>
    internal int Next(H264SliceHeader header, H264SequenceParameterSet sequenceParameterSet)
    {
        var settings = sequenceParameterSet.PictureOrderCount;
        var picture = header.Picture;
        var maxFrameNumber = 1 << sequenceParameterSet.Log2MaxFrameNumber;
        int top;
        int bottom;
        if (settings.Type == TypeLeastSignificantBits)
        {
            top = LeastSignificantBitsCount(header, settings, out var mostSignificantBits);
            bottom = top + picture.DeltaPictureOrderCountBottom;
            if (header.NetworkAbstractionLayerReferenceIndicator != 0)
            {
                _previousMostSignificantBits = mostSignificantBits;
                _previousLeastSignificantBits = picture.PictureOrderCountLeastSignificantBits;
            }
        }
        else
        {
            var offset = FrameNumberOffset(header, maxFrameNumber);
            var counts = settings.Type == TypeCycle ? CycleCount(header, settings, offset) : DirectCount(header, offset);
            top = counts.Top;
            bottom = counts.Bottom;
            _previousFrameNumberOffset = offset;
        }

        _previousFrameNumber = picture.FrameNumber;
        _topAfterReset = top - Math.Min(top, bottom);
        return Math.Min(top, bottom);
    }

    /// <summary>Works out the field counts for type 1 (8.2.1.2).</summary>
    /// <param name="header">The slice header.</param>
    /// <param name="settings">The picture order count settings.</param>
    /// <param name="offset">The frame number offset.</param>
    /// <returns>The top and bottom field counts.</returns>
    private static H264FieldCounts CycleCount(H264SliceHeader header, H264PictureOrderCountSettings settings, int offset)
    {
        var cycle = settings.OffsetForReferenceFrame.Length;
        var absolute = cycle != 0 ? offset + header.Picture.FrameNumber : 0;
        if (header.NetworkAbstractionLayerReferenceIndicator == 0 && absolute > 0)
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

        if (header.NetworkAbstractionLayerReferenceIndicator == 0)
        {
            expected += settings.OffsetForNonReference;
        }

        var top = expected + header.Picture.DeltaPictureOrderCount0;
        return new(top, top + settings.OffsetForTopToBottom + header.Picture.DeltaPictureOrderCount1);
    }

    /// <summary>Works out the field counts for type 2 (8.2.1.3).</summary>
    /// <param name="header">The slice header.</param>
    /// <param name="offset">The frame number offset.</param>
    /// <returns>The top and bottom field counts, which are equal.</returns>
    private static H264FieldCounts DirectCount(H264SliceHeader header, int offset)
    {
        var count = 0;
        if (!header.IsInstantaneousDecodingRefresh)
        {
            count = (offset + header.Picture.FrameNumber) << 1;
            if (header.NetworkAbstractionLayerReferenceIndicator == 0)
            {
                count -= NonReferenceAdjust;
            }
        }

        return new(count, count);
    }

    /// <summary>Works out the frame number offset for the types that count frames (8.2.1.2 and 8.2.1.3).</summary>
    /// <param name="header">The slice header.</param>
    /// <param name="maxFrameNumber">The range of frame numbers.</param>
    /// <returns>The offset.</returns>
    private int FrameNumberOffset(H264SliceHeader header, int maxFrameNumber)
    {
        if (header.IsInstantaneousDecodingRefresh)
        {
            return 0;
        }

        return _previousFrameNumber > header.Picture.FrameNumber ? _previousFrameNumberOffset + maxFrameNumber : _previousFrameNumberOffset;
    }

    /// <summary>Works out the top field count for type 0 (8.2.1.1).</summary>
    /// <param name="header">The slice header.</param>
    /// <param name="settings">The picture order count settings.</param>
    /// <param name="mostSignificantBits">Receives the most significant part.</param>
    /// <returns>The top field count.</returns>
    private int LeastSignificantBitsCount(H264SliceHeader header, H264PictureOrderCountSettings settings, out int mostSignificantBits)
    {
        if (header.IsInstantaneousDecodingRefresh)
        {
            _previousMostSignificantBits = 0;
            _previousLeastSignificantBits = 0;
        }

        var range = 1 << settings.Log2MaxLeastSignificantBits;
        var leastSignificantBits = header.Picture.PictureOrderCountLeastSignificantBits;
        mostSignificantBits = _previousMostSignificantBits;
        var half = range >> 1;
        if (leastSignificantBits < _previousLeastSignificantBits && _previousLeastSignificantBits - leastSignificantBits >= half)
        {
            mostSignificantBits = _previousMostSignificantBits + range;
        }
        else if (leastSignificantBits > _previousLeastSignificantBits && leastSignificantBits - _previousLeastSignificantBits > half)
        {
            mostSignificantBits = _previousMostSignificantBits - range;
        }

        return mostSignificantBits + leastSignificantBits;
    }
}
