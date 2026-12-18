// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>An inverse finite-state transition for a particular symbol and following state.</summary>
/// <param name="PreviousState">The state that emits this symbol and can decode to the following state.</param>
/// <param name="Bits">The extra bits selecting the following state.</param>
/// <param name="BitCount">The width of those extra bits.</param>
internal readonly record struct ZstandardEncodeTransition(byte PreviousState, byte Bits, byte BitCount);
