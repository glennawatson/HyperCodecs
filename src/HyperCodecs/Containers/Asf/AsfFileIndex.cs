// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>Everything an ASF file's headers, data packets and indexes say, gathered in one pass when the file is opened.</summary>
/// <param name="Scan">The media objects and their fragments, in pooled arrays that the container returns.</param>
/// <param name="Tracks">The exposed streams, in the order of their stream properties objects.</param>
/// <param name="SeekTrack">The track whose key frames seeks land on.</param>
/// <param name="Duration">How long the file plays, in seconds.</param>
/// <param name="Seek">The index that finds key frame packets, or <see langword="null"/> when the file has none this reader can use; the container gives its list back.</param>
internal readonly record struct AsfFileIndex(AsfScanResult Scan, MediaTrack[] Tracks, int SeekTrack, double Duration, AsfSeekIndex? Seek);
