// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mjpeg;

/// <summary>The parameters for transmitting a non-interlaced baseline sequential JPEG frame.</summary>
/// <param name="Width">The width in pixels, a multiple of eight from 8 to 2040.</param>
/// <param name="Height">The height in pixels, a multiple of eight from 8 to 2040.</param>
/// <param name="Sampling">The sampling factors the frame uses.</param>
/// <param name="RestartInterval">The number of coded units between restart markers; zero for a scan without restart markers.</param>
[System.Diagnostics.DebuggerDisplay("JpegRtpFrameFormat: {ToString(),nq}")]
public readonly record struct JpegRtpFrameFormat(int Width, int Height, JpegRtpSampling Sampling, ushort RestartInterval);
