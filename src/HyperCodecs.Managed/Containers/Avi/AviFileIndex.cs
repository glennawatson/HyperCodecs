// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Avi;

/// <summary>Everything an AVI file's headers and chunks say, gathered in one pass when the file is opened.</summary>
/// <param name="Packets">The chunks of stream data in file order, in an array rented from the shared pool that the container returns.</param>
/// <param name="Count">The packets in use at the start of <paramref name="Packets"/>.</param>
/// <param name="Tracks">The exposed streams, in stream order.</param>
/// <param name="Duration">How long the file plays, in seconds.</param>
internal readonly record struct AviFileIndex(AviPacket[] Packets, int Count, MediaTrack[] Tracks, double Duration);
