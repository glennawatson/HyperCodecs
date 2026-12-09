// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>The frame quantizer and deltas, resolved separately for each segment.</summary>
/// <param name="Index">The index within the corresponding table or partition list.</param>
/// <param name="LumaConstantDelta">The signed offset for the luma DC quantizer.</param>
/// <param name="WalshConstantDelta">The signed offset for the Walsh DC quantizer.</param>
/// <param name="WalshRemainingDelta">The signed offset for the Walsh AC quantizer.</param>
/// <param name="ChromaConstantDelta">The signed offset for the chroma DC quantizer.</param>
/// <param name="ChromaRemainingDelta">The signed offset for the chroma AC quantizer.</param>
internal readonly record struct Vp8VideoQuantizers(int Index, int LumaConstantDelta, int WalshConstantDelta, int WalshRemainingDelta, int ChromaConstantDelta, int ChromaRemainingDelta)
{
    /// <summary>The number of bits in the base quantizer index.</summary>
    private const int IndexBits = 7;

    /// <summary>The magnitude width of a signed quantizer offset.</summary>
    private const int DeltaBits = 4;

    /// <summary>The largest legal quantizer table index.</summary>
    private const int MaximumIndex = (1 << IndexBits) - 1;

    /// <summary>The upper bound on the chroma DC multiplier.</summary>
    private const int MaximumChromaAverage = 132;

    /// <summary>The lower bound on the luma Walsh AC multiplier.</summary>
    private const int MinimumWalshDetail = 8;

    /// <summary>The percentage scale of the luma Walsh AC multiplier.</summary>
    private const int WalshDetailScale = 155;

    /// <summary>The denominator used for scaling by an integer percentage.</summary>
    private const int Percent = 100;

    /// <summary>Reads the base quantizer and five signed deltas in wire order.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <returns>The decoded values for the current frame or prediction unit.</returns>
    internal static Vp8VideoQuantizers Read(scoped ref Vp8Boolean bits) =>
        new(
            bits.Literal(IndexBits),
            bits.OptionalSigned(DeltaBits),
            bits.OptionalSigned(DeltaBits),
            bits.OptionalSigned(DeltaBits),
            bits.OptionalSigned(DeltaBits),
            bits.OptionalSigned(DeltaBits));

    /// <summary>Resolves and clamps the dequantization factors for one segment.</summary>
    /// <param name="index">The index within the corresponding table or partition list.</param>
    /// <returns>The adjusted values used in reconstruction.</returns>
    internal Vp8Quantization Resolve(int index)
    {
        var constantCoefficientQuantizers = Vp8Tables.AverageQuantizers;
        var remainingCoefficientQuantizers = Vp8Tables.DetailQuantizers;
        return new(
            constantCoefficientQuantizers[Clamp(index + LumaConstantDelta)],
            remainingCoefficientQuantizers[Clamp(index)],
            constantCoefficientQuantizers[Clamp(index + WalshConstantDelta)] << 1,
            Math.Max(MinimumWalshDetail, (remainingCoefficientQuantizers[Clamp(index + WalshRemainingDelta)] * WalshDetailScale) / Percent),
            Math.Min(MaximumChromaAverage, (int)constantCoefficientQuantizers[Clamp(index + ChromaConstantDelta)]),
            remainingCoefficientQuantizers[Clamp(index + ChromaRemainingDelta)]);
    }

    /// <summary>Limits an index to the supported table range.</summary>
    /// <param name="index">The index within the corresponding table or partition list.</param>
    /// <returns>The value limited to the legal prediction range.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Clamp(int index) => Math.Clamp(index, 0, MaximumIndex);
}
