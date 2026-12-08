// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>The size and timing of one audio frame in an elementary stream.</summary>
/// <param name="HeaderLength">The bytes at the start of the frame that the decoder is not given.</param>
/// <param name="Length">The frame's length, header included.</param>
/// <param name="Samples">The samples for each channel the frame holds.</param>
/// <param name="SampleRate">The samples a second.</param>
/// <param name="Channels">The channels.</param>
/// <param name="Codec">The coding of the frame: AAC, layer 3, or layer 1 and 2 for MPEG audio.</param>
internal readonly record struct MpegTsAudioFrame(int HeaderLength, int Length, int Samples, int SampleRate, int Channels, MediaCodec Codec);
