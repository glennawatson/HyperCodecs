// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>What an ASF file's header object says.</summary>
/// <param name="Properties">The file properties.</param>
/// <param name="Tracks">The exposed streams as tracks, in the order their stream properties objects come.</param>
/// <param name="SeekStream">The stream number seeks and indexes follow: the first picture stream, or the first stream when there is none.</param>
/// <param name="SeekTrack">The index of the track of the seek stream.</param>
/// <param name="End">The offset of the first byte after the header object.</param>
internal readonly record struct AsfHeader(AsfFileProperties Properties, MediaTrack[] Tracks, int SeekStream, int SeekTrack, long End);
