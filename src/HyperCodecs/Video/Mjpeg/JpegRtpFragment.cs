// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mjpeg;

/// <summary>Describes one RTP/JPEG payload and how much of the frame it consumed.</summary>
/// <param name="PayloadLength">The number of written bytes, including JPEG payload headers.</param>
/// <param name="ScanBytesWritten">The number of encoded scan bytes to add to the fragment offset.</param>
/// <param name="IsLast">Whether the enclosing RTP packet must set its marker bit.</param>
[System.Diagnostics.DebuggerDisplay("JpegRtpFragment: {ToString(),nq}")]
public readonly record struct JpegRtpFragment(int PayloadLength, int ScanBytesWritten, bool IsLast);
