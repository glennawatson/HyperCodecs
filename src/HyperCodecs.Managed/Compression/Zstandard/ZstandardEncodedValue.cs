// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>The finite-state symbol and extra bits representing a sequence value.</summary>
/// <param name="Symbol">The finite-state alphabet entry.</param>
/// <param name="ExtraBits">The right-aligned distance above the symbol's base.</param>
/// <param name="BitCount">The required number of extra bits.</param>
internal readonly record struct ZstandardEncodedValue(int Symbol, uint ExtraBits, int BitCount);
