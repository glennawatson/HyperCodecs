// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>One state of a Zstandard finite-state entropy table.</summary>
/// <param name="Baseline">The first state reachable from this entry.</param>
/// <param name="Symbol">The symbol emitted by this entry.</param>
/// <param name="BitCount">The number of bits used to select the next state.</param>
internal readonly record struct ZstandardFiniteStateEntry(ushort Baseline, byte Symbol, byte BitCount);
