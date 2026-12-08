// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes the reverse point transform stored in an Annex K marker (T.801 A.3.10).</summary>
/// <param name="TileIndex">The zero-based tile index, or -1 for the main header.</param>
/// <param name="Payload">The NLT fields starting at the component selector, without the marker code or length. Keep the memory unchanged while encoding.</param>
[DebuggerDisplay("Tile {TileIndex}, {Payload.Length} bytes")]
public readonly record struct Jpeg2000NonlinearTransformSegment(int TileIndex, ReadOnlyMemory<byte> Payload);
