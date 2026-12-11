// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Dds;

/// <summary>Interpolates BC7 endpoints with the integer weights in ARB_texture_compression_bptc.</summary>
internal static class DdsBc7Palette
{
    /// <summary>The binary fractional precision of interpolation weights.</summary>
    internal const int WeightBits = 6;

    /// <summary>The weight at the second endpoint.</summary>
    internal const ushort WeightOne = 1 << WeightBits;

    /// <summary>The bias for integer rounding.</summary>
    private const ushort Round = WeightOne >> 1;

    /// <summary>Gets whether weight lookup can use an in-register byte shuffle.</summary>
    internal static bool CanShuffle => Vector128.IsHardwareAccelerated;

    /// <summary>Gets the two-, three-, and four-bit interpolation weights in index order.</summary>
    private static ReadOnlySpan<byte> Weights =>
    [
        0, 0x15, 0x2B, 0x40,
        0, 0x09, 0x12, 0x1B, 0x25, 0x2E, 0x37, 0x40,
        0, 0x04, 0x09, 0x0D, 0x11, 0x15, 0x1A, 0x1E, 0x22, 0x26, 0x2B, 0x2F, 0x33, 0x37, 0x3C, 0x40,
    ];

    /// <summary>Interpolates only the selected texels for a mode 6 block.</summary>
    /// <param name="destination">The top-left pixel of the output block.</param>
    /// <param name="stride">The byte pitch between output rows.</param>
    /// <param name="first">The first packed RGBA endpoint.</param>
    /// <param name="second">The second packed RGBA endpoint.</param>
    /// <param name="indices">The 63 stored index bits, with the anchor's high bit omitted.</param>
    internal static void WriteFourBitBlock(Span<byte> destination, int stride, uint first, uint second, ulong indices)
    {
        const int WeightCount = 16;
        const int SelectorBits = 4;
        const ulong AnchorMask = (1UL << (SelectorBits - 1)) - 1;
        const uint Replicate = 0x01010101;
        var weights = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(Weights[^WeightCount..]));
        var low = Vector128.WidenLower(Vector128.Create(first).AsByte());
        var high = Vector128.WidenLower(Vector128.Create(second).AsByte());
        var origin = (low << WeightBits) + Vector128.Create(Round);
        var delta = high - low;
        var redGreenBlueAlpha = (indices & AnchorMask) | ((indices & ~AnchorMask) << 1);
        ref var output = ref MemoryMarshal.GetReference(destination);
        for (var row = 0; row < DdsBlockDecoder.Edge; row++)
        {
            var packed = (uint)redGreenBlueAlpha;
            var selectors = Vector128.Create(packed, packed >> SelectorBits, packed >> (SelectorBits + SelectorBits), packed >> (WeightCount - SelectorBits));
            var lookup = ((selectors & Vector128.Create((uint)WeightCount - 1)) * Vector128.Create(Replicate)).AsByte();
            var amounts = Vector128.Shuffle(weights, lookup);
            Blend(origin, delta, Vector128.WidenLower(amounts), Vector128.WidenUpper(amounts)).StoreUnsafe(ref output, (nuint)(row * stride));
            redGreenBlueAlpha >>= WeightCount;
        }
    }

    /// <summary>Interpolates the endpoints once for each index that can be stored.</summary>
    /// <param name="palette">A power-of-two-sized palette for the selected index width.</param>
    /// <param name="first">The packed first RGBA endpoint.</param>
    /// <param name="second">The packed second RGBA endpoint.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Build(Span<uint> palette, uint first, uint second) =>
        Build(palette, first, second, Vector128.IsHardwareAccelerated);

    /// <summary>Interpolates a palette with the selected scalar or vector implementation.</summary>
    /// <param name="palette">A power-of-two-sized palette for the selected index width.</param>
    /// <param name="first">The packed first RGBA endpoint.</param>
    /// <param name="second">The packed second RGBA endpoint.</param>
    /// <param name="vectorized">Whether to interpolate several entries at a time.</param>
    internal static void Build(Span<uint> palette, uint first, uint second, bool vectorized)
    {
        const int Bias = 4;
        var weights = Weights.Slice(palette.Length - Bias, palette.Length);
        if (vectorized)
        {
            BuildVector(palette, weights, first, second);
            return;
        }

        for (var index = 0; index < weights.Length; index++)
        {
            // Two independently interpolated channels per word, leaving space for the weighted sum.
            const uint EvenBytes = 0x00FF00FF;
            const uint BiasPerChannel = 0x00200020;
            const int ByteBits = DdsBc7Endpoints.ChannelBits;
            var weight = weights[index];
            var inverse = (uint)(WeightOne - weight);
            var even = (((first & EvenBytes) * inverse) + ((second & EvenBytes) * weight) + BiasPerChannel) >> WeightBits;
            var odd = ((((first >> ByteBits) & EvenBytes) * inverse) + (((second >> ByteBits) & EvenBytes) * weight) + BiasPerChannel) >> WeightBits;
            palette[index] = (even & EvenBytes) | ((odd & EvenBytes) << ByteBits);
        }
    }

    /// <summary>Interpolates four RGBA palette entries at a time.</summary>
    /// <param name="palette">The output palette.</param>
    /// <param name="weights">The interpolation weights.</param>
    /// <param name="first">The first packed endpoint.</param>
    /// <param name="second">The second packed endpoint.</param>
    private static void BuildVector(Span<uint> palette, ReadOnlySpan<byte> weights, uint first, uint second)
    {
        const int Batch = 4;
        const int Third = 2;
        const int Fourth = 3;
        var low = Vector128.WidenLower(Vector128.Create(first).AsByte());
        var high = Vector128.WidenLower(Vector128.Create(second).AsByte());
        var delta = high - low;
        var origin = (low << WeightBits) + Vector128.Create(Round);
        for (var index = 0; index < weights.Length; index += Batch)
        {
            var pair0 = SubsetWeights(weights[index], weights[index + 1]);
            var pair1 = SubsetWeights(weights[index + Third], weights[index + Fourth]);
            Blend(origin, delta, pair0, pair1).AsUInt32().StoreUnsafe(ref MemoryMarshal.GetReference(palette), (nuint)index);
        }
    }

    /// <summary>Returns four interpolated pixels using byte-exact BPTC rounding.</summary>
    /// <param name="origin">The first endpoint multiplied by 64 plus the rounding bias.</param>
    /// <param name="delta">The signed difference from the first endpoint to the second.</param>
    /// <param name="lowerWeights">The weights for the first two texels.</param>
    /// <param name="upperWeights">The weights for the last two texels.</param>
    /// <returns>Four packed RGBA8 texels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Blend(Vector128<ushort> origin, Vector128<ushort> delta, Vector128<ushort> lowerWeights, Vector128<ushort> upperWeights)
    {
        var first = (origin + (delta * lowerWeights)) >>> WeightBits;
        var second = (origin + (delta * upperWeights)) >>> WeightBits;
        return Vector128.Narrow(first, second);
    }

    /// <summary>Repeats each weight across the four channel lanes of its pixel.</summary>
    /// <param name="first">The first index weight.</param>
    /// <param name="second">The second index weight.</param>
    /// <returns>Two groups of four equal lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> SubsetWeights(byte first, byte second) =>
        Vector128.Create(Vector64.Create((ushort)first), Vector64.Create((ushort)second));
}
