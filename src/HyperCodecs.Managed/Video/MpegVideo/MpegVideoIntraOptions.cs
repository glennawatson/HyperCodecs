// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The coding, time base and initial quantizer used for a progressive MPEG video sequence.</summary>
/// <param name="Codec">MPEG-1 Video or MPEG-2 Video.</param>
/// <param name="FrameRate">The frame rate stored in the sequence header.</param>
/// <param name="Quantizer">The starting quantizer code from 1 to 31. Larger values use fewer bits.</param>
[DebuggerDisplay("{Codec}, {FrameRate}, quantizer {Quantizer}")]
public readonly record struct MpegVideoIntraOptions(MediaCodec Codec, MpegVideoFrameRate FrameRate, int Quantizer);
