// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>The part of an edge within one row.</summary>
/// <param name="Start">The column at its upper end.</param>
/// <param name="End">The column at its lower end.</param>
/// <param name="Height">Its height within the row, negative when the edge ran upward.</param>
internal readonly record struct ShapePiece(float Start, float End, float Height);
