// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Estimates JPEG encoding quality from marker segments without decoding image samples.</summary>
public static class JpegQuality
{
    /// <summary>Estimates the quality of the first discrete cosine transform frame using its first component's quantisation table.</summary>
    /// <param name="jpeg">The encoded bytes through at least the first scan header.</param>
    /// <param name="quality">The closest Annex K luminance scale on a 1 to 100 range, or zero when unavailable.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>Whether an estimate was possible. JPEG does not store an encoder quality setting, so custom tables can give different estimates.</returns>
    public static bool TryEstimate(ReadOnlySpan<byte> jpeg, out int quality, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var table = JpegQualityScan.ReadPrimaryTable(jpeg, cancellationToken);
        var sum = JpegQualityScale.Sum(table);
        quality = sum == 0 ? 0 : JpegQualityScale.ClosestQuality(sum, table.Length != JpegDiscreteCosineTransformOrder.Coefficients);
        return quality != 0;
    }
}
