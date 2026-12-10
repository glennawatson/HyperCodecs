// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>Paints a shape's coverage in one premultiplied colour, over what is beneath.</summary>
/// <param name="Color">The colour as a premultiplied pixel word.</param>
[DebuggerDisplay("SolidShapePainter Color {Color}")]
internal readonly record struct SolidShapePainter(uint Color) : IShapePainter
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Paint(Span<byte> row, int y, ReadOnlySpan<byte> coverage, int x) =>
        CoverageRows.Over(row.Slice(x * FramePixel.Bytes, coverage.Length * FramePixel.Bytes), coverage, Color);
}
