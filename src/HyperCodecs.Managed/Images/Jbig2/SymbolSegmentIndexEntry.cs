// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The segment number and its associated data.</summary>
/// <typeparam name="T">The type of the indexed segment data.</typeparam>
/// <param name="Number">The segment number.</param>
/// <param name="Value">The segment data.</param>
/// <param name="Occupied">Whether this slot contains an entry.</param>
internal readonly record struct SymbolSegmentIndexEntry<T>(uint Number, T Value, bool Occupied);
