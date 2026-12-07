// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mjpeg;

/// <summary>The fixed chroma sampling modes for a baseline JPEG RTP payload.</summary>
public enum JpegRtpSampling
{
    /// <summary>One chroma sample per two horizontal luma pixels (RFC 2435 type 0).</summary>
    Yuv422 = 0,

    /// <summary>One chroma sample per two horizontal and vertical luma pixels (RFC 2435 type 1).</summary>
    Yuv420 = 1,
}
