// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>Writes one row of a shape's coverage into the image. Implemented by structs so each painter compiles into its own loop.</summary>
internal interface IShapePainter
{
    /// <summary>Paints a run of coverage.</summary>
    /// <param name="row">The image row.</param>
    /// <param name="y">The row's index.</param>
    /// <param name="coverage">The coverage of each pixel in the run, 0 to 255.</param>
    /// <param name="x">The column of the run's first pixel.</param>
    void Paint(Span<byte> row, int y, ReadOnlySpan<byte> coverage, int x);
}
