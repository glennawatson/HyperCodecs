// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Vorbis;

/// <summary>A run of spectrum lines mapping to one discrete Bark frequency.</summary>
/// <param name="End">The index immediately after this run.</param>
/// <param name="TwiceCosine">Twice the cosine of the band's normalized angle.</param>
internal readonly record struct VorbisLineSpectralPairBand(int End, double TwiceCosine);
