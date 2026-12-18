// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Vorbis;

/// <summary>The configuration of a Vorbis Floor 0 curve.</summary>
/// <param name="Order">The number of line spectral pair angles.</param>
/// <param name="AmplitudeBits">The width of the coded amplitude.</param>
/// <param name="AmplitudeOffset">The curve's maximum log amplitude in decibels.</param>
/// <param name="BookIndices">The stream codebooks selected by the floor packet.</param>
/// <param name="ShortBands">The Bark frequency runs for short blocks.</param>
/// <param name="LongBands">The Bark frequency runs for long blocks.</param>
internal sealed record VorbisLineSpectralPairFloor(
    int Order,
    int AmplitudeBits,
    int AmplitudeOffset,
    byte[] BookIndices,
    ReadOnlyMemory<VorbisLineSpectralPairBand> ShortBands,
    ReadOnlyMemory<VorbisLineSpectralPairBand> LongBands);
