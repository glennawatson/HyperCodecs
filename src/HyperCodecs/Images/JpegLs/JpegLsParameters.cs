// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.JpegLs;

/// <summary>The preset and derived parameters for a JPEG-LS scan.</summary>
/// <param name="MaxValue">The highest sample value.</param>
/// <param name="Near">The maximum absolute reconstruction error.</param>
/// <param name="Thresholds">The gradient quantization and context reset thresholds.</param>
/// <param name="Range">The number of distinct quantized residuals.</param>
/// <param name="ResidualBits">The binary width of an escaped residual.</param>
/// <param name="Limit">The limited Golomb code length for a regular symbol.</param>
internal readonly record struct JpegLsParameters(
    int MaxValue,
    int Near,
    JpegLsPreset Thresholds,
    int Range,
    int ResidualBits,
    int Limit)
{
    /// <summary>The highest allowed NEAR value.</summary>
    private const int MaxNear = 255;

    /// <summary>The smallest precision used in LIMIT.</summary>
    private const int MinBits = 2;

    /// <summary>The minimum contribution of BPP to LIMIT.</summary>
    private const int MinLimitBits = 8;

    /// <summary>Gets the JPEG-LS quantization bin centre spacing.</summary>
    internal int Step => Near + Near + 1;

    /// <summary>Validates and derives the parameters defined by T.87 A.2.</summary>
    /// <param name="precision">The frame sample precision in bits.</param>
    /// <param name="near">The scan reconstruction error bound.</param>
    /// <param name="preset">The preset values, with zero requesting defaults.</param>
    /// <returns>The complete scan parameters.</returns>
    /// <exception cref="InvalidDataException">The effective sample range or error bound is invalid.</exception>
    internal static JpegLsParameters Create(int precision, int near, JpegLsPreset preset)
    {
        var precisionMaximum = (1 << precision) - 1;
        var maxValue = preset.MaxValue == 0 ? precisionMaximum : preset.MaxValue;
        if (maxValue > precisionMaximum || near > Math.Min(MaxNear, maxValue >> 1))
        {
            throw new InvalidDataException("JPEG-LS MAXVAL or NEAR is out of range.");
        }

        var thresholds = preset.Resolve(maxValue, near);
        var range = ((maxValue + near + near) / (near + near + 1)) + 1;
        var bits = Math.Max(MinBits, BitOperations.Log2((uint)maxValue) + 1);
        var limitBase = bits + Math.Max(MinLimitBits, bits);
        return new(maxValue, near, thresholds, range, BitOperations.Log2((uint)(range - 1)) + 1, limitBase + limitBase);
    }
}
