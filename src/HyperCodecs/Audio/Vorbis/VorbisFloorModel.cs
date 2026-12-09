// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Vorbis;

/// <summary>A configured Vorbis floor, represented by either line spectral pairs or predicted points.</summary>
/// <param name="LineSpectralPair">The Floor 0 configuration, if present.</param>
/// <param name="Points">The Floor 1 configuration, if present.</param>
internal readonly record struct VorbisFloorModel(VorbisLineSpectralPairFloor? LineSpectralPair, VorbisFloor? Points);
