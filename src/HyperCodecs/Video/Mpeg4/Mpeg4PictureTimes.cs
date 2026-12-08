// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Follows the time of the pictures of a layer, which direct prediction needs to scale the vectors of the next anchor picture (ISO/IEC 14496-2 section 7.6.7).</summary>
internal sealed class Mpeg4PictureTimes
{
    /// <summary>The number of fields in a frame.</summary>
    private const int FieldsPerFrame = 2;

    /// <summary>The field distance that stands in for a pair of pictures whose times are inconsistent.</summary>
    private const int FallbackBidirectionalField = 2;

    /// <summary>The field distance that stands in for a pair of pictures whose times are inconsistent.</summary>
    private const int FallbackAnchorField = 4;

    /// <summary>The whole seconds counted so far.</summary>
    private long _timeBase;

    /// <summary>The whole seconds counted as of the previous anchor.</summary>
    private long _lastTimeBase;

    /// <summary>The time of the previous anchor picture.</summary>
    private long _lastAnchorTime;

    /// <summary>The distance between frames, found from the first bidirectional picture.</summary>
    private int _frameDistance;

    /// <summary>Gets the time from the previous anchor picture to the latest one, in time increments.</summary>
    internal int AnchorDistance { get; private set; }

    /// <summary>Gets the time from the previous anchor picture to the bidirectional picture, in time increments.</summary>
    internal int BidirectionalDistance { get; private set; }

    /// <summary>Gets the distance between the anchors in field periods.</summary>
    internal int AnchorFieldDistance { get; private set; }

    /// <summary>Gets the distance from the previous anchor to the bidirectional picture in field periods.</summary>
    internal int BidirectionalFieldDistance { get; private set; }

    /// <summary>Forgets the times, as at the start of a stream.</summary>
    internal void Reset()
    {
        _timeBase = 0;
        _lastTimeBase = 0;
        _lastAnchorTime = 0;
        _frameDistance = 0;
        AnchorDistance = 0;
        BidirectionalDistance = 0;
        AnchorFieldDistance = 0;
        BidirectionalFieldDistance = 0;
    }

    /// <summary>Forgets the distance between frames, so that the next bidirectional picture finds it again, as each layer header asks.</summary>
    internal void ForgetFrameDistance() => _frameDistance = 0;

    /// <summary>Takes in the time of a picture.</summary>
    /// <param name="header">The picture header.</param>
    /// <param name="resolution">The number of time increments in a second.</param>
    /// <param name="progressive">Whether the layer is progressive.</param>
    /// <returns><see langword="false"/> when the times of a bidirectional picture are inconsistent and the picture must be skipped.</returns>
    internal bool Update(in Mpeg4PlaneHeader header, int resolution, bool progressive)
    {
        if (header.Type != Mpeg4PictureType.Bidirectional)
        {
            _lastTimeBase = _timeBase;
            _timeBase += header.ModuloTimeBase;
            var time = (_timeBase * resolution) + header.TimeIncrement;
            AnchorDistance = (ushort)(time - _lastAnchorTime);
            _lastAnchorTime = time;
            return true;
        }

        var bidirectionalTime = ((_lastTimeBase + header.ModuloTimeBase) * resolution) + header.TimeIncrement;
        BidirectionalDistance = (ushort)(AnchorDistance - (_lastAnchorTime - bidirectionalTime));
        if (AnchorDistance <= BidirectionalDistance || AnchorDistance <= AnchorDistance - BidirectionalDistance)
        {
            return false;
        }

        return UpdateFieldTimes(bidirectionalTime, progressive);
    }

    /// <summary>Divides rounding half away from zero.</summary>
    /// <param name="value">The numerator.</param>
    /// <param name="divisor">The positive divisor.</param>
    /// <returns>The rounded quotient.</returns>
    private static long RoundedDivide(long value, long divisor) => (value >= 0 ? value + (divisor >> 1) : value - (divisor >> 1)) / divisor;

    /// <summary>Works out the distances in field periods that interlaced direct prediction uses.</summary>
    /// <param name="bidirectionalTime">The time of the bidirectional picture.</param>
    /// <param name="progressive">Whether the layer is progressive.</param>
    /// <returns><see langword="false"/> when the picture must be skipped.</returns>
    private bool UpdateFieldTimes(long bidirectionalTime, bool progressive)
    {
        if (_frameDistance == 0)
        {
            _frameDistance = BidirectionalDistance;
        }

        var previous = RoundedDivide(_lastAnchorTime - AnchorDistance, _frameDistance);
        AnchorFieldDistance = (ushort)((RoundedDivide(_lastAnchorTime, _frameDistance) - previous) * FieldsPerFrame);
        BidirectionalFieldDistance = (ushort)((RoundedDivide(bidirectionalTime, _frameDistance) - previous) * FieldsPerFrame);
        if (AnchorFieldDistance > BidirectionalFieldDistance && BidirectionalFieldDistance > 1)
        {
            return true;
        }

        BidirectionalFieldDistance = FallbackBidirectionalField;
        AnchorFieldDistance = FallbackAnchorField;
        return progressive;
    }
}
