// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>What a track builder reads: one elementary stream and the track number it becomes.</summary>
/// <param name="Data">The stream's pieces and packetized elementary stream packet starts.</param>
/// <param name="Elementary">The joined elementary stream.</param>
/// <param name="Track">The number of the track the stream becomes.</param>
internal readonly record struct MpegTsTrackInput(MpegTsStreamData Data, FileWindow Elementary, int Track);
