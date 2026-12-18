// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>What the table of contents of an Opus packet says about its frames.</summary>
/// <param name="Mode">The coding the frames use.</param>
/// <param name="Bandwidth">The audio bandwidth.</param>
/// <param name="FrameSamples">The samples at 48 kHz in each frame.</param>
/// <param name="Stereo">Whether the frames are stereo.</param>
/// <param name="FrameCount">The frames in the packet.</param>
internal readonly record struct OpusPacketInformation(OpusMode Mode, OpusBandwidth Bandwidth, int FrameSamples, bool Stereo, int FrameCount);
