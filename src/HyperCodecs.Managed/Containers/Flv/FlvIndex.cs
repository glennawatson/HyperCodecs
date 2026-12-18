// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Flv;

/// <summary>Everything an FLV file's tags say, gathered in one pass when the file is opened.</summary>
/// <param name="Packets">The coded pictures and sound frames in file order, in an array rented from the shared pool that the container returns.</param>
/// <param name="Count">The packets in use at the start of <paramref name="Packets"/>.</param>
/// <param name="Tracks">The streams, video first.</param>
/// <param name="Duration">How long the file plays, in seconds.</param>
internal readonly record struct FlvIndex(FlvPacket[] Packets, int Count, MediaTrack[] Tracks, double Duration);
