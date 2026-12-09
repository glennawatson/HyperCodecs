// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Webp;

/// <summary>The six dequantization factors for a VP8 frame.</summary>
/// <param name="LumaConstantCoefficient">The factor for the luma block's constant coefficient.</param>
/// <param name="LumaRemainingCoefficients">The factor for the other luma block coefficients.</param>
/// <param name="WalshConstantCoefficient">The factor for the constant coefficient of the luma Walsh transform.</param>
/// <param name="WalshRemainingCoefficients">The factor for the other luma Walsh transform coefficients.</param>
/// <param name="ChromaConstantCoefficient">The factor for the chroma block's constant coefficient.</param>
/// <param name="ChromaRemainingCoefficients">The factor for the other chroma block coefficients.</param>
internal readonly record struct Vp8Quantization(
    int LumaConstantCoefficient,
    int LumaRemainingCoefficients,
    int WalshConstantCoefficient,
    int WalshRemainingCoefficients,
    int ChromaConstantCoefficient,
    int ChromaRemainingCoefficients)
{
    /// <summary>The bit width of the frame quantization index.</summary>
    private const int IndexBits = 7;

    /// <summary>The bit width of each quantization delta magnitude.</summary>
    private const int DeltaBits = 4;

    /// <summary>The largest quantization table index.</summary>
    private const int MaximumIndex = (1 << IndexBits) - 1;

    /// <summary>The largest allowed chroma average factor.</summary>
    private const int MaximumChromaAverage = 132;

    /// <summary>The Walsh average scaling factor.</summary>
    private const int WalshAverageScale = 2;

    /// <summary>The Walsh detail scaling percentage.</summary>
    private const int WalshDetailScale = 155;

    /// <summary>The divisor for the Walsh detail scaling percentage.</summary>
    private const int Percent = 100;

    /// <summary>The minimum allowed Walsh detail factor.</summary>
    private const int MinimumWalshDetail = 8;

    /// <summary>Reads the quantizer indices and resolves the factors.</summary>
    /// <param name="header">The frame header stream.</param>
    /// <returns>The dequantization factors.</returns>
    internal static Vp8Quantization Read(scoped ref Vp8Boolean header)
    {
        var index = header.Literal(IndexBits);
        var lumaConstantIndex = ReadIndex(ref header, index);
        var walshConstantIndex = ReadIndex(ref header, index);
        var walshRemainingIndex = ReadIndex(ref header, index);
        var chromaConstantIndex = ReadIndex(ref header, index);
        var chromaRemainingIndex = ReadIndex(ref header, index);
        var constantCoefficientQuantizers = Vp8Tables.AverageQuantizers;
        var remainingCoefficientQuantizers = Vp8Tables.DetailQuantizers;
        return new(
            constantCoefficientQuantizers[lumaConstantIndex],
            remainingCoefficientQuantizers[index],
            constantCoefficientQuantizers[walshConstantIndex] * WalshAverageScale,
            Math.Max(MinimumWalshDetail, (remainingCoefficientQuantizers[walshRemainingIndex] * WalshDetailScale) / Percent),
            Math.Min(MaximumChromaAverage, (int)constantCoefficientQuantizers[chromaConstantIndex]),
            remainingCoefficientQuantizers[chromaRemainingIndex]);
    }

    /// <summary>Applies a signed delta and clips the quantizer index range.</summary>
    /// <param name="header">The frame header stream.</param>
    /// <param name="index">The base quantization index.</param>
    /// <returns>The valid adjusted index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadIndex(scoped ref Vp8Boolean header, int index) =>
        Math.Clamp(index + header.OptionalSigned(DeltaBits), 0, MaximumIndex);
}
