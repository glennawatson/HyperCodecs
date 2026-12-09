// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>A decoded frame kept as a reference for later pictures, with how it is marked (clause 8.2.5 of ITU-T H.264).</summary>
[DebuggerDisplay("H264ReferencePicture: frame {FrameNumber}, long term {IsLongTerm}")]
internal sealed class H264ReferencePicture
{
    /// <summary>Initializes a new instance of the <see cref="H264ReferencePicture"/> class.</summary>
    /// <param name="picture">The decoded frame.</param>
    /// <param name="frameNumber">The frame_num of the frame.</param>
    internal H264ReferencePicture(H264Picture picture, int frameNumber)
    {
        Picture = picture;
        FrameNumber = frameNumber;
        FrameNumberWrap = frameNumber;
        PictureOrderCount = picture.PictureOrderCount;
    }

    /// <summary>Gets the decoded frame.</summary>
    internal H264Picture Picture { get; private set; }

    /// <summary>Gets or sets the frame_num of the frame.</summary>
    internal int FrameNumber { get; set; }

    /// <summary>Gets or sets the picture order count of the frame as the pictures after it see it, which a memory reset makes 0.</summary>
    internal int PictureOrderCount { get; set; }

    /// <summary>Gets or sets the frame number made relative to the frame being decoded, so it counts up through wraps.</summary>
    internal int FrameNumberWrap { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame is a long-term reference.</summary>
    internal bool IsLongTerm { get; set; }

    /// <summary>Gets or sets the long-term frame index when the frame is a long-term reference.</summary>
    internal int LongTermFrameIndex { get; set; }

    /// <summary>Makes the entry describe a frame that has just been decoded: a short-term reference.</summary>
    /// <param name="frameNumber">The frame_num of the frame.</param>
    /// <param name="pictureOrderCount">The picture order count of the frame.</param>
    internal void Reset(int frameNumber, int pictureOrderCount)
    {
        PictureOrderCount = pictureOrderCount;
        FrameNumber = frameNumber;
        FrameNumberWrap = frameNumber;
        IsLongTerm = false;
        LongTermFrameIndex = 0;
    }

    /// <summary>Makes this entry a copy of another, so a slice can keep the marking the frame had when the slice was read.</summary>
    /// <param name="other">The entry to copy.</param>
    internal void Assign(H264ReferencePicture other)
    {
        Picture = other.Picture;
        PictureOrderCount = other.PictureOrderCount;
        FrameNumber = other.FrameNumber;
        FrameNumberWrap = other.FrameNumberWrap;
        IsLongTerm = other.IsLongTerm;
        LongTermFrameIndex = other.LongTermFrameIndex;
    }
}
