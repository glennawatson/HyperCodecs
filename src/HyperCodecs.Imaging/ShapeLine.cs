// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>A transformed path segment, top end first, before it is clipped to the image.</summary>
/// <param name="Top">The upper end.</param>
/// <param name="Bottom">The lower end, strictly below the upper.</param>
/// <param name="Direction">1 when the segment ran downward, -1 when it ran upward.</param>
[DebuggerDisplay("ShapeLine Top {Top}, Bottom {Bottom}, Direction {Direction}")]
internal readonly record struct ShapeLine(Vector2 Top, Vector2 Bottom, int Direction)
{
    /// <summary>Gets the column where the line crosses a row coordinate.</summary>
    /// <param name="y">The row coordinate.</param>
    /// <returns>The column coordinate.</returns>
    internal double ColumnAt(double y) => Top.X + ((y - Top.Y) * ((double)Bottom.X - Top.X) / ((double)Bottom.Y - Top.Y));

    /// <summary>Gets the row coordinate where the line crosses a column; only asked of a line that is not vertical.</summary>
    /// <param name="x">The column coordinate.</param>
    /// <returns>The row coordinate.</returns>
    internal double RowAt(double x) => Top.Y + ((x - Top.X) * ((double)Bottom.Y - Top.Y) / ((double)Bottom.X - Top.X));
}
