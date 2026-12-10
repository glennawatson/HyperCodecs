// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Applies colour matrix weights to pixels split into red, green, blue and alpha planes, so each multiply works on one channel of
/// several pixels and no lane is spent on alpha. The arithmetic per channel matches <see cref="ColorMatrixRows"/> exactly.
/// </summary>
internal static class ColorMatrixPlanes
{
    /// <summary>Half a step, added before truncating so the conversion rounds to nearest.</summary>
    private const float Half = 0.5F;

    /// <summary>Gets a byte shuffle that turns four pixels into four planes of four bytes, and back again.</summary>
    private static Vector128<byte> Transpose
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector128.Create(0x0C080400U, 0x0D090501U, 0x0E0A0602U, 0x0F0B0703U).AsByte();
    }

    /// <summary>Gets the 32-bit shuffle that puts the two halves' planes of a 256-bit vector side by side.</summary>
    private static Vector256<uint> Gather
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector256.Create(0x0U, 0x4U, 0x1U, 0x5U, 0x2U, 0x6U, 0x3U, 0x7U);
    }

    /// <summary>Gets the 32-bit shuffle that undoes <see cref="Gather"/>.</summary>
    private static Vector256<uint> Scatter
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector256.Create(0x0U, 0x2U, 0x4U, 0x6U, 0x1U, 0x3U, 0x5U, 0x7U);
    }

    /// <summary>Applies the weights to eight pixels.</summary>
    /// <param name="pixels">The premultiplied pixels.</param>
    /// <param name="weights">The weights.</param>
    /// <returns>The adjusted pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<byte> Apply(Vector256<byte> pixels, in ColorMatrixWeights weights)
    {
        // A 256-bit byte shuffle indexes the whole vector, so the upper half's indices point 16 bytes further on.
        var lanes = Vector256.Create(Transpose, Transpose + Vector128.Create((byte)Vector128<byte>.Count));
        var planes = Vector256.Shuffle(Vector256.Shuffle(pixels, lanes).AsUInt32(), Gather).AsByte();
        var redGreen = Vector256.WidenLower(planes);
        var blueAlpha = Vector256.WidenUpper(planes);
        var red = Vector256.ConvertToSingle(Vector256.WidenLower(redGreen).AsInt32());
        var green = Vector256.ConvertToSingle(Vector256.WidenUpper(redGreen).AsInt32());
        var blue = Vector256.ConvertToSingle(Vector256.WidenLower(blueAlpha).AsInt32());
        var alpha = Vector256.ConvertToSingle(Vector256.WidenUpper(blueAlpha).AsInt32());
        var newAlpha = weights.Alpha * alpha;
        var outRed = Channel(red, green, blue, alpha, weights.Red, newAlpha);
        var outGreen = Channel(red, green, blue, alpha, weights.Green, newAlpha);
        var outBlue = Channel(red, green, blue, alpha, weights.Blue, newAlpha);
        var outAlpha = Vector256.ConvertToInt32(Vector256.Max(newAlpha, Vector256<float>.Zero) + Vector256.Create(Half));
        var packed = Vector256.Narrow(Vector256.Narrow(outRed, outGreen).AsUInt16(), Vector256.Narrow(outBlue, outAlpha).AsUInt16());
        return Vector256.Shuffle(Vector256.Shuffle(packed.AsUInt32(), Scatter).AsByte(), lanes);
    }

    /// <summary>Applies the weights to four pixels.</summary>
    /// <param name="pixels">The premultiplied pixels.</param>
    /// <param name="weights">The weights.</param>
    /// <returns>The adjusted pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> Apply(Vector128<byte> pixels, in ColorMatrixWeights weights)
    {
        var planes = Vector128.Shuffle(pixels, Transpose);
        var redGreen = Vector128.WidenLower(planes);
        var blueAlpha = Vector128.WidenUpper(planes);
        var red = Vector128.ConvertToSingle(Vector128.WidenLower(redGreen).AsInt32());
        var green = Vector128.ConvertToSingle(Vector128.WidenUpper(redGreen).AsInt32());
        var blue = Vector128.ConvertToSingle(Vector128.WidenLower(blueAlpha).AsInt32());
        var alpha = Vector128.ConvertToSingle(Vector128.WidenUpper(blueAlpha).AsInt32());
        var newAlpha = weights.Alpha.GetLower() * alpha;
        var outRed = Channel(red, green, blue, alpha, weights.Red, newAlpha);
        var outGreen = Channel(red, green, blue, alpha, weights.Green, newAlpha);
        var outBlue = Channel(red, green, blue, alpha, weights.Blue, newAlpha);
        var outAlpha = Vector128.ConvertToInt32(Vector128.Max(newAlpha, Vector128<float>.Zero) + Vector128.Create(Half));
        var packed = Vector128.Narrow(Vector128.Narrow(outRed, outGreen).AsUInt16(), Vector128.Narrow(outBlue, outAlpha).AsUInt16());
        return Vector128.Shuffle(packed, Transpose);
    }

    /// <summary>Computes one output plane, keeps it between zero and the new alpha, and rounds it.</summary>
    /// <param name="red">The input red plane.</param>
    /// <param name="green">The input green plane.</param>
    /// <param name="blue">The input blue plane.</param>
    /// <param name="alpha">The input alpha plane.</param>
    /// <param name="weights">The output channel's weights.</param>
    /// <param name="newAlpha">The output alpha plane before rounding.</param>
    /// <returns>The rounded output plane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Channel(Vector256<float> red, Vector256<float> green, Vector256<float> blue, Vector256<float> alpha, in ColorMatrixChannel weights, Vector256<float> newAlpha)
    {
        var output = Vector256.FusedMultiplyAdd(
            weights.FromAlpha,
            alpha,
            Vector256.FusedMultiplyAdd(weights.FromBlue, blue, Vector256.FusedMultiplyAdd(weights.FromGreen, green, weights.FromRed * red)));
        return Vector256.ConvertToInt32(Vector256.Min(Vector256.Max(output, Vector256<float>.Zero), newAlpha) + Vector256.Create(Half));
    }

    /// <summary>Computes one output plane of four pixels, keeps it between zero and the new alpha, and rounds it.</summary>
    /// <param name="red">The input red plane.</param>
    /// <param name="green">The input green plane.</param>
    /// <param name="blue">The input blue plane.</param>
    /// <param name="alpha">The input alpha plane.</param>
    /// <param name="weights">The output channel's weights.</param>
    /// <param name="newAlpha">The output alpha plane before rounding.</param>
    /// <returns>The rounded output plane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Channel(Vector128<float> red, Vector128<float> green, Vector128<float> blue, Vector128<float> alpha, in ColorMatrixChannel weights, Vector128<float> newAlpha)
    {
        var output = Vector128.FusedMultiplyAdd(
            weights.FromAlpha.GetLower(),
            alpha,
            Vector128.FusedMultiplyAdd(weights.FromBlue.GetLower(), blue, Vector128.FusedMultiplyAdd(weights.FromGreen.GetLower(), green, weights.FromRed.GetLower() * red)));
        return Vector128.ConvertToInt32(Vector128.Min(Vector128.Max(output, Vector128<float>.Zero), newAlpha) + Vector128.Create(Half));
    }
}
