// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mp4;

/// <summary>One encoded H.263 picture to be stored as a 3GP video sample.</summary>
/// <param name="Data">An entire byte-aligned H.263 picture, beginning at its picture start code.</param>
/// <param name="Duration">The positive duration in the track's clock units.</param>
/// <param name="IsSync">Whether the picture can be decoded without preceding samples.</param>
[System.Diagnostics.DebuggerDisplay("{Data.Length} bytes, {Duration} ticks, sync: {IsSync}")]
public readonly record struct H263ThreeGpSample(ReadOnlyMemory<byte> Data, uint Duration, bool IsSync);
