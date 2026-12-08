// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images;

/// <summary>Interleaves byte sample planes into straight RGBA without reading the destination.</summary>
internal static class PlanarRedGreenBlueAlpha8
{
    /// <summary>The blue byte in one packed pixel.</summary>
    private const int Blue = 2;

    /// <summary>The opacity byte in one packed pixel.</summary>
    private const int Alpha = 3;

    /// <summary>Packs matching RGB planes and optional opacity into one row.</summary>
    /// <param name="red">The red samples.</param>
    /// <param name="green">The green samples.</param>
    /// <param name="blue">The blue samples.</param>
    /// <param name="alpha">The opacity samples, or empty for opaque pixels.</param>
    /// <param name="destination">The packed output row.</param>
    internal static void Write(ReadOnlySpan<byte> red, ReadOnlySpan<byte> green, ReadOnlySpan<byte> blue, ReadOnlySpan<byte> alpha, Span<byte> destination)
    {
        var x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var redStart = ref MemoryMarshal.GetReference(red);
            ref var greenStart = ref MemoryMarshal.GetReference(green);
            ref var blueStart = ref MemoryMarshal.GetReference(blue);
            ref var alphaStart = ref MemoryMarshal.GetReference(alpha);
            for (; x <= red.Length - Vector128<byte>.Count; x += Vector128<byte>.Count)
            {
                var offset = (nuint)x;
                var redLanes = Vector128.LoadUnsafe(ref redStart, offset);
                var greenLanes = Vector128.LoadUnsafe(ref greenStart, offset);
                var blueLanes = Vector128.LoadUnsafe(ref blueStart, offset);
                var alphaLanes = alpha.IsEmpty ? Vector128.Create(byte.MaxValue) : Vector128.LoadUnsafe(ref alphaStart, offset);
                WriteBlock(destination[(x * ImageSize.PixelBytes)..], redLanes, greenLanes, blueLanes, alphaLanes);
            }
        }

        for (; x < red.Length; x++)
        {
            var pixel = destination[(x * ImageSize.PixelBytes)..];
            pixel[0] = red[x];
            pixel[1] = green[x];
            pixel[Blue] = blue[x];
            pixel[Alpha] = alpha.IsEmpty ? byte.MaxValue : alpha[x];
        }
    }

    /// <summary>Interleaves sixteen pixels using the byte and word zips.</summary>
    /// <param name="destination">The packed block destination.</param>
    /// <param name="red">The contiguous red samples.</param>
    /// <param name="green">The contiguous green samples.</param>
    /// <param name="blue">The contiguous blue samples.</param>
    /// <param name="alpha">The contiguous alpha samples.</param>
    internal static void WriteBlock(Span<byte> destination, Vector128<byte> red, Vector128<byte> green, Vector128<byte> blue, Vector128<byte> alpha)
    {
        WriteHalf(destination, VectorZip.LowerBytes(red, green), VectorZip.LowerBytes(blue, alpha));
        WriteHalf(destination[(Vector128<byte>.Count + Vector128<byte>.Count)..], VectorZip.UpperBytes(red, green), VectorZip.UpperBytes(blue, alpha));
    }

    /// <summary>Combines RG and BA pairs into a half block of packed pixels.</summary>
    /// <param name="destination">The output span.</param>
    /// <param name="redGreenPairs">Interleaved red and green.</param>
    /// <param name="blueAlphaPairs">Interleaved blue and alpha.</param>
    private static void WriteHalf(Span<byte> destination, Vector128<byte> redGreenPairs, Vector128<byte> blueAlphaPairs)
    {
        VectorZip.LowerWords(redGreenPairs, blueAlphaPairs).CopyTo(destination);
        VectorZip.UpperWords(redGreenPairs, blueAlphaPairs).CopyTo(destination[Vector128<byte>.Count..]);
    }
}
