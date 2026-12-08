// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>One elementary stream that a program map table lists.</summary>
/// <param name="PacketIdentifier">The packet identifier of the stream's packets.</param>
/// <param name="StreamType">The stream type, which names the coding.</param>
internal readonly record struct MpegTsElementaryStream(int PacketIdentifier, int StreamType);
