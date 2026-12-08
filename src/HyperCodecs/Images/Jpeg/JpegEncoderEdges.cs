// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Extends converted rows without reloading or reconverting replicated edge pixels.</summary>
internal static class JpegEncoderEdges
{
    /// <summary>Replicates the last converted row of each component block (T.81 A.2.4).</summary>
    /// <param name="planes">Consecutive eight-by-eight sample blocks.</param>
    /// <param name="rows">The number of rows already converted, at least one.</param>
    internal static void RepeatLastRow(Span<float> planes, int rows)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        var firstMissing = rows * Side;
        for (var offset = 0; offset < planes.Length; offset += Block)
        {
            var plane = planes.Slice(offset, Block);
            var last = plane.Slice(firstMissing - Side, Side);
            for (var next = firstMissing; next < Block; next += Side)
            {
                last.CopyTo(plane[next..]);
            }
        }
    }
}
