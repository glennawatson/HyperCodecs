// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Fills rows of premultiplied pixels with one premultiplied colour. Every path uses integer arithmetic and gives identical bytes.</summary>
internal static class FillRows
{
    /// <summary>Picks the row operation for a blend mode and colour alpha, skipping fills that change nothing.</summary>
    /// <param name="blend">The blend mode.</param>
    /// <param name="alpha">The colour's alpha.</param>
    /// <returns>The row operation.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The blend mode is unknown.</exception>
    internal static FillMode Choose(ImageBlendMode blend, byte alpha) =>
        blend switch
        {
            ImageBlendMode.Source => FillMode.Replace,
            ImageBlendMode.SourceOver when alpha == byte.MaxValue => FillMode.Replace,
            ImageBlendMode.SourceOver or ImageBlendMode.Plus when alpha == 0 => FillMode.Nothing,
            ImageBlendMode.SourceOver => FillMode.Over,
            ImageBlendMode.Plus => FillMode.Add,
            _ => throw new ArgumentOutOfRangeException(nameof(blend), blend, "The blend mode is not known."),
        };

    /// <summary>Applies a row operation with the fastest vectors available.</summary>
    /// <param name="mode">The row operation.</param>
    /// <param name="row">The row's pixels as little-endian words.</param>
    /// <param name="word">The premultiplied colour as a little-endian word.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Apply(FillMode mode, Span<uint> row, uint word) =>
        Apply(mode, row, word, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);

    /// <summary>Applies a row operation with the chosen vector widths, so tests can reach each path.</summary>
    /// <param name="mode">The row operation.</param>
    /// <param name="row">The row's pixels as little-endian words.</param>
    /// <param name="word">The premultiplied colour as a little-endian word.</param>
    /// <param name="wide">Whether to use 256-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    /// <param name="narrow">Whether to use 128-bit vectors. Only pass <see langword="true"/> where they are accelerated.</param>
    internal static void Apply(FillMode mode, Span<uint> row, uint word, bool wide, bool narrow)
    {
        switch (mode)
        {
            case FillMode.Replace:
            {
                row.Fill(word);
                break;
            }

            case FillMode.Over:
            {
                Over(MemoryMarshal.AsBytes(row), word, wide, narrow);
                break;
            }

            case FillMode.Add:
            {
                Add(MemoryMarshal.AsBytes(row), word, wide, narrow);
                break;
            }

            default:
            {
                // FillMode.Nothing changes no pixel.
                break;
            }
        }
    }

    /// <summary>Draws the colour over each pixel: the colour plus the pixel scaled by the colour's transparency.</summary>
    /// <param name="row">The row's bytes.</param>
    /// <param name="word">The premultiplied colour.</param>
    /// <param name="wide">Whether to use 256-bit vectors.</param>
    /// <param name="narrow">Whether to use 128-bit vectors.</param>
    private static void Over(Span<byte> row, uint word, bool wide, bool narrow)
    {
        Span<byte> colourBytes = stackalloc byte[FramePixel.Bytes];
        MemoryMarshal.Write(colourBytes, word);
        var inverse = (byte)(byte.MaxValue - colourBytes[FramePixel.AlphaIndex]);
        var index = 0;
        ref var start = ref MemoryMarshal.GetReference(row);
        if (wide)
        {
            var colour = Vector256.Create(word).AsByte();
            var factor = Vector256.Create(inverse);
            for (; index <= row.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                (colour + ByteScale.Multiply(Vector256.LoadUnsafe(ref start, (nuint)index), factor)).StoreUnsafe(ref start, (nuint)index);
            }
        }

        if (narrow)
        {
            var colour = Vector128.Create(word).AsByte();
            var factor = Vector128.Create(inverse);
            for (; index <= row.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                (colour + ByteScale.Multiply(Vector128.LoadUnsafe(ref start, (nuint)index), factor)).StoreUnsafe(ref start, (nuint)index);
            }
        }

        for (; index < row.Length; index++)
        {
            row[index] = (byte)(colourBytes[index & FramePixel.AlphaIndex] + ByteScale.DivideBy255(row[index] * inverse));
        }
    }

    /// <summary>Adds the colour to each pixel, stopping each byte at 255.</summary>
    /// <param name="row">The row's bytes.</param>
    /// <param name="word">The premultiplied colour.</param>
    /// <param name="wide">Whether to use 256-bit vectors.</param>
    /// <param name="narrow">Whether to use 128-bit vectors.</param>
    private static void Add(Span<byte> row, uint word, bool wide, bool narrow)
    {
        var index = 0;
        ref var start = ref MemoryMarshal.GetReference(row);
        if (wide)
        {
            var colour = Vector256.Create(word).AsByte();
            for (; index <= row.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                Vector256.AddSaturate(Vector256.LoadUnsafe(ref start, (nuint)index), colour).StoreUnsafe(ref start, (nuint)index);
            }
        }

        if (narrow)
        {
            var colour = Vector128.Create(word).AsByte();
            for (; index <= row.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                Vector128.AddSaturate(Vector128.LoadUnsafe(ref start, (nuint)index), colour).StoreUnsafe(ref start, (nuint)index);
            }
        }

        Span<byte> colourBytes = stackalloc byte[FramePixel.Bytes];
        MemoryMarshal.Write(colourBytes, word);
        for (; index < row.Length; index++)
        {
            row[index] = (byte)Math.Min(byte.MaxValue, row[index] + colourBytes[index & FramePixel.AlphaIndex]);
        }
    }
}
