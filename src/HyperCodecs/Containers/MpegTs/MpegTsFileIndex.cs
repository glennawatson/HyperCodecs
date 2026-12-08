// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegProgram;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>What reading a transport stream found.</summary>
/// <param name="Packets">The packets of every track in file order, in a pooled array.</param>
/// <param name="Count">The packets in use at the start of <paramref name="Packets"/>.</param>
/// <param name="Tracks">The tracks.</param>
/// <param name="Segments">For each track, where its elementary stream's bytes lie in the file, in pooled lists the container gives back.</param>
/// <param name="Duration">The playing time in seconds.</param>
internal readonly record struct MpegTsFileIndex(MpegTsPacket[] Packets, int Count, MediaTrack[] Tracks, ContainerPooledList<MpegProgramVideoSegment>[] Segments, double Duration);
