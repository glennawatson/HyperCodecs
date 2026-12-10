// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The part of an edge within one row, in 1/1024ths of a pixel.</summary>
/// <param name="Start">The column at its upper end, inside the image.</param>
/// <param name="End">The column at its lower end, inside the image.</param>
/// <param name="Height">Its height within the row, 1 to 1,024 steps.</param>
/// <param name="Direction">1 when the edge ran downward, -1 when it ran upward.</param>
[DebuggerDisplay("ShapePiece Start {Start}, End {End}, Height {Height}, Direction {Direction}")]
internal readonly record struct ShapePiece(int Start, int End, int Height, int Direction);
