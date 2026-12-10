// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The rasteriser's working buffers.</summary>
/// <param name="Edges">The edges, sorted by top.</param>
/// <param name="Count">The edges used.</param>
/// <param name="Active">The indices of the edges crossing the current row.</param>
/// <param name="Cells">The row's cover for each cell, then its area for each cell, kept zero between rows.</param>
/// <param name="Coverage">The row's coverage bytes.</param>
/// <param name="Width">The image width.</param>
[DebuggerDisplay("ShapeRows Edges {Edges}, Count {Count}, Active {Active}, Cells {Cells}")]
internal readonly record struct ShapeRows(ShapeEdge[] Edges, int Count, int[] Active, int[] Cells, byte[] Coverage, int Width);
