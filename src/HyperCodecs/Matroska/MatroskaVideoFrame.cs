// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Matroska;

/// <summary>One pre-encoded video frame to be written as a Matroska SimpleBlock.</summary>
/// <param name="Data">The entire codec packet in the form required by its Matroska mapping.</param>
/// <param name="Timestamp">The nonnegative presentation time, rounded to the nearest millisecond.</param>
/// <param name="IsKeyFrame">Whether the packet is independently decodable using the track configuration.</param>
[System.Diagnostics.DebuggerDisplay("MatroskaVideoFrame: {ToString(),nq}")]
public readonly record struct MatroskaVideoFrame(ReadOnlyMemory<byte> Data, TimeSpan Timestamp, bool IsKeyFrame);
