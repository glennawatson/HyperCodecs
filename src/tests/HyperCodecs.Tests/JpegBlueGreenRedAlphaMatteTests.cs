// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks exact white compositing for every possible eight-bit channel and alpha.</summary>
public sealed class JpegBlueGreenRedAlphaMatteTests
{
    /// <summary>The zero-based position of the red byte in BGRA.</summary>
    private const int RedChannel = 2;

    /// <summary>The largest eight-bit colour or opacity value.</summary>
    private const int Maximum = byte.MaxValue;

    /// <summary>The numerator adjustment that rounds to the nearest sample.</summary>
    private const int Round = 127;

    /// <summary>Checks all colour and alpha combinations on the scalar and four-pixel paths.</summary>
    /// <param name="cancellationToken">Cancels checking between opacity values.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Composite_AllChannelAndOpacityPairs_AgreeWithReference(CancellationToken cancellationToken) =>
        await Assert.That(MatchesEveryPair(cancellationToken)).IsTrue();

    /// <summary>Computes Source Over for a straight channel and an opaque white background.</summary>
    /// <param name="channel">The unassociated colour sample.</param>
    /// <param name="alpha">The opacity sample.</param>
    /// <returns>The rounded composited sample.</returns>
    internal static byte Reference(int channel, int alpha) => (byte)(((channel * alpha) + (Maximum * (Maximum - alpha)) + Round) / Maximum);

    /// <summary>Checks all sample pairs against the independent integer formula.</summary>
    /// <param name="cancellationToken">Cancels checking.</param>
    /// <returns>Whether the scalar and vector results match.</returns>
    private static bool MatchesEveryPair(CancellationToken cancellationToken)
    {
        const int Lanes = JpegDiscreteCosineTransformOrder.Side;
        Span<byte> source = stackalloc byte[Lanes * ImageSize.PixelBytes];
        for (var alpha = 0; alpha <= Maximum; alpha++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var channel = 0; channel <= Maximum; channel += Lanes)
            {
                LoadSamples(source, channel, alpha);
                if (!MatchesBothWidths(source, alpha))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks the portable four-pixel path and the eight-pixel path when supported.</summary>
    /// <param name="source">The eight straight BGRA samples.</param>
    /// <param name="alpha">The input opacity.</param>
    /// <returns>Whether each available vector path matches the scalar reference.</returns>
    private static bool MatchesBothWidths(ReadOnlySpan<byte> source, int alpha)
    {
        var first = source[..Vector128<byte>.Count];
        var last = source[Vector128<byte>.Count..];
        var low = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(first));
        var high = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(last));
        if (!MatchesVector(first, JpegBlueGreenRedAlphaMatte.Composite(low), alpha) || !MatchesVector(last, JpegBlueGreenRedAlphaMatte.Composite(high), alpha))
        {
            return false;
        }

        if (!Avx2.IsSupported)
        {
            return true;
        }

        var wide = JpegBlueGreenRedAlphaMatte.CompositeWide(Vector256.Create(low, high));
        return MatchesVector(first, wide.GetLower(), alpha) && MatchesVector(last, wide.GetUpper(), alpha);
    }

    /// <summary>Fills each lane with different RGB values to check colour order as well as rounding.</summary>
    /// <param name="source">The packed source vector.</param>
    /// <param name="first">The first channel value in this group.</param>
    /// <param name="alpha">The common opacity of the four pixels.</param>
    private static void LoadSamples(Span<byte> source, int first, int alpha)
    {
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            var value = first + (offset / ImageSize.PixelBytes);
            source[offset] = (byte)value;
            source[offset + 1] = (byte)(value ^ alpha);
            source[offset + RedChannel] = (byte)(Maximum - value);
            source[offset + JpegBlueGreenRedAlphaMatte.AlphaIndex] = (byte)alpha;
        }
    }

    /// <summary>Checks the red, green and blue lanes of each composited pixel.</summary>
    /// <param name="source">The four input BGRA pixels.</param>
    /// <param name="result">The four resulting RGBX pixels.</param>
    /// <param name="alpha">The input opacity.</param>
    /// <returns>Whether every colour channel matches the reference.</returns>
    private static bool MatchesVector(ReadOnlySpan<byte> source, Vector128<byte> result, int alpha)
    {
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            for (var channel = 0; channel <= RedChannel; channel++)
            {
                var input = source[offset + RedChannel - channel];
                var expected = Reference(input, alpha);
                if (result.GetElement(offset + channel) != expected || JpegBlueGreenRedAlphaMatte.Composite(input, alpha) != expected)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
