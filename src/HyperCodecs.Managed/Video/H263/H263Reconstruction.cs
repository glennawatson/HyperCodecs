// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Reconstructs the decoder's reference samples from the levels written by the encoder.</summary>
internal static class H263Reconstruction
{
    /// <summary>Replaces an intra block or adds an inter residual in place.</summary>
    /// <param name="target">The block in the reconstruction plane.</param>
    /// <param name="levels">The emitted levels in natural order. The transform may overwrite them.</param>
    /// <param name="quantizer">The macroblock quantizer.</param>
    /// <param name="intra">Whether the constant coefficient is separately coded.</param>
    /// <param name="last">The last coded coefficient position in zigzag order.</param>
    internal static void Write(H263BlockRegion target, Span<int> levels, int quantizer, bool intra, int last)
    {
        var output = target.Plane.AsSpan(target.Offset);
        if (!intra && last == 0)
        {
            JpegInverseDiscreteCosineTransform.AddConstant(H263Coefficients.DequantizeNonzero(levels[0], quantizer), output, target.Stride);
            return;
        }

        for (var index = intra ? 1 : 0; index < levels.Length; index++)
        {
            var level = levels[index];
            if (level != 0)
            {
                levels[index] = H263Coefficients.DequantizeNonzero(level, quantizer);
            }
        }

        if (intra)
        {
            levels[0] *= JpegDiscreteCosineTransformOrder.Side;
            VideoDiscreteCosineTransformBlock.WriteIntra(levels, output, target.Stride);
            return;
        }

        VideoDiscreteCosineTransformBlock.AddResidual(levels, output, target.Stride);
    }
}
