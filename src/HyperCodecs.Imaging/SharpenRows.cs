// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Moves premultiplied pixels away from their blur.</summary>
internal static class SharpenRows
{
    /// <summary>Writes original + amount × (original − blurred) over the original, rounded, each channel in 0 to 255 and each colour no greater than its alpha.</summary>
    /// <param name="row">The original pixels, changed in place.</param>
    /// <param name="blurred">The blurred pixels, the same length.</param>
    /// <param name="amount">How far to move.</param>
    internal static void Apply(Span<byte> row, ReadOnlySpan<byte> blurred, float amount)
    {
        ref var original = ref MemoryMarshal.GetReference(row);
        ref var soft = ref MemoryMarshal.GetReference(blurred);
        var strength = Vector128.Create(amount);
        var index = 0;
        for (; index <= row.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var sharp = Vector128.LoadUnsafe(ref original, (nuint)index);
            var smooth = Vector128.LoadUnsafe(ref soft, (nuint)index);
            var sharpLow = Vector128.WidenLower(sharp);
            var sharpHigh = Vector128.WidenUpper(sharp);
            var smoothLow = Vector128.WidenLower(smooth);
            var smoothHigh = Vector128.WidenUpper(smooth);
            var first = Move(Vector128.WidenLower(sharpLow), Vector128.WidenLower(smoothLow), strength);
            var second = Move(Vector128.WidenUpper(sharpLow), Vector128.WidenUpper(smoothLow), strength);
            var third = Move(Vector128.WidenLower(sharpHigh), Vector128.WidenLower(smoothHigh), strength);
            var fourth = Move(Vector128.WidenUpper(sharpHigh), Vector128.WidenUpper(smoothHigh), strength);
            Vector128.Narrow(Vector128.Narrow(first, second), Vector128.Narrow(third, fourth)).StoreUnsafe(ref original, (nuint)index);
        }

        for (; index < row.Length; index += FramePixel.Bytes)
        {
            var pixel = Move(Channels(row[index..]), Channels(blurred[index..]), strength);
            for (var channel = 0; channel < FramePixel.Bytes; channel++)
            {
                row[index + channel] = (byte)pixel.GetElement(channel);
            }
        }
    }

    /// <summary>Widens one pixel's four bytes to four lanes.</summary>
    /// <param name="pixel">The pixel's bytes and anything after them.</param>
    /// <returns>The channels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Channels(ReadOnlySpan<byte> pixel) =>
        Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(MemoryMarshal.Read<uint>(pixel)).AsByte()));

    /// <summary>Moves one pixel's channels away from the blur and rounds them as a premultiplied pixel.</summary>
    /// <param name="sharp">The original channels.</param>
    /// <param name="smooth">The blurred channels.</param>
    /// <param name="amount">How far to move.</param>
    /// <returns>The rounded channels.</returns>
    private static Vector128<uint> Move(Vector128<uint> sharp, Vector128<uint> smooth, Vector128<float> amount)
    {
        var original = Vector128.ConvertToSingle(sharp.AsInt32());
        var moved = Vector128.FusedMultiplyAdd(amount, original - Vector128.ConvertToSingle(smooth.AsInt32()), original);
        return ResampleRows.Round(moved);
    }
}
