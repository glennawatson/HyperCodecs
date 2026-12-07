// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Matroska;

/// <summary>Describes the only track in a Matroska video written by <see cref="MatroskaVideoEncoder"/>.</summary>
/// <param name="Codec">The coding of every packet in the track.</param>
/// <param name="Width">The coded width in pixels.</param>
/// <param name="Height">The coded height in pixels.</param>
/// <param name="CodecPrivate">The initialization bytes specified by the codec mapping.</param>
/// <param name="DefaultFrameDuration">The fixed frame duration, or zero to omit the duration fields.</param>
[System.Diagnostics.DebuggerDisplay("MatroskaVideoTrack: {ToString(),nq}")]
public readonly record struct MatroskaVideoTrack(MatroskaVideoCodec Codec, int Width, int Height, ReadOnlyMemory<byte> CodecPrivate, TimeSpan DefaultFrameDuration);
