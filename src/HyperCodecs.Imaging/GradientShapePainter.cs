// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Imaging;

/// <summary>Paints a shape's coverage with a gradient, over what is beneath.</summary>
/// <param name="Gradient">The gradient.</param>
/// <param name="Colors">A row of working colours, at least as long as the image is wide.</param>
[DebuggerDisplay("GradientShapePainter Gradient {Gradient}, Colors {Colors}")]
internal readonly record struct GradientShapePainter(ImageGradient Gradient, uint[] Colors) : IShapePainter
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Paint(Span<byte> row, int y, ReadOnlySpan<byte> coverage, int x)
    {
        var colors = Colors.AsSpan(0, coverage.Length);
        GradientRows.Write(Gradient, y, x, colors);
        CoverageRows.Over(row.Slice(x * FramePixel.Bytes, coverage.Length * FramePixel.Bytes), coverage, MemoryMarshal.AsBytes(colors));
    }
}
