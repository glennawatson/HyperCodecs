// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Tests the separately encoded VP8 alpha plane from RFC 9649.</summary>
public sealed class WebpAlphaTests
{
    /// <summary>A width covering complete SIMD groups and a scalar tail.</summary>
    private const int Width = 9;

    /// <summary>The height of the generated alpha sample grid.</summary>
    private const int Height = 3;

    /// <summary>The sample count in the generated grid.</summary>
    private const int Samples = Width * Height;

    /// <summary>The byte offset of alpha in an RGBA pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The offset of the ALPH filter field.</summary>
    private const int FilterShift = 2;

    /// <summary>The wire value of the vertical predictor.</summary>
    private const int Vertical = 2;

    /// <summary>The wire value of the clamped gradient predictor.</summary>
    private const int Gradient = 3;

    /// <summary>Checks all four predictors, with wrapping and untouched colour channels.</summary>
    /// <param name="mode">The RFC 9649 predictor value.</param>
    /// <param name="cancellationToken">Cancels generation and alpha decoding.</param>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Vertical)]
    [Arguments(Gradient)]
    public void AlphaFilters_RestoreGeneratedSamples(int mode, CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        const int Cases = 128;
        Gen.Byte.Array[Samples].Sample(
            samples => RoundTrip(samples, mode, cancellationToken),
            seed: Seed,
            iter: Cases,
            threads: 1);
    }

    /// <summary>Rejects reserved methods, truncated data, and alpha planes with too many samples.</summary>
    /// <param name="payloadHexadecimal">The alpha chunk payload in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("00")]
    [Arguments("00FF00")]
    [Arguments("0100")]
    [Arguments("02FF")]
    [Arguments("03FF")]
    public async Task InvalidAlphaPayload_RejectsMalformedData(string payloadHexadecimal, CancellationToken cancellationToken)
    {
        var payload = Convert.FromHexString(payloadHexadecimal);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => WebpAlpha.Decode(payload, new(1, 1), output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Writes the reference residuals and verifies every RGBA pixel after decoding.</summary>
    /// <param name="samples">The original alpha plane.</param>
    /// <param name="mode">The chosen filter.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether reconstructed alpha and original RGB exactly match.</returns>
    private static bool RoundTrip(byte[] samples, int mode, CancellationToken cancellationToken)
    {
        const byte OriginalColour = 0x3A;
        const int IgnoredFlags = 0xD0;
        Span<byte> payload = stackalloc byte[Samples + 1];
        Span<byte> output = stackalloc byte[Samples * ImageSize.PixelBytes];
        output.Fill(OriginalColour);
        payload[0] = (byte)(IgnoredFlags | (mode << FilterShift));
        for (var index = 0; index < samples.Length; index++)
        {
            payload[index + 1] = (byte)(samples[index] - Reference(samples, index, mode));
        }

        WebpAlpha.Decode(payload, new(Width, Height), output, cancellationToken);
        for (var index = 0; index < samples.Length; index++)
        {
            var pixel = output.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            if (pixel[Alpha] != samples[index] || pixel[..Alpha].ContainsAnyExcept(OriginalColour))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Computes the wire prediction using original rather than decoded samples.</summary>
    /// <param name="samples">The original alpha plane.</param>
    /// <param name="index">The position to encode.</param>
    /// <param name="mode">The filter.</param>
    /// <returns>The expected prediction.</returns>
    private static int Reference(ReadOnlySpan<byte> samples, int index, int mode)
    {
        if (mode == 0 || index == 0)
        {
            return 0;
        }

        if (index < Width)
        {
            return samples[index - 1];
        }

        var top = samples[index - Width];
        if (mode == Vertical || index % Width == 0)
        {
            return top;
        }

        var left = samples[index - 1];
        return mode == Gradient ? Math.Clamp(left + top - samples[index - Width - 1], 0, byte.MaxValue) : left;
    }
}
