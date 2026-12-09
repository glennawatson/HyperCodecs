// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Ktx;

namespace HyperCodecs.Tests;

/// <summary>Checks texture channel orders, expansion and vector tails.</summary>
public sealed class KtxTexelRowsTests
{
    /// <summary>Checks nine texels so RGB and BGR exercise both a vector and the tail.</summary>
    /// <param name="identifier">The OpenGL component format.</param>
    /// <param name="texelHexadecimal">One stored texel in hexadecimal.</param>
    /// <param name="redGreenBlueAlphaHexadecimal">Its expected four RGBA8 bytes.</param>
    /// <param name="cancellationToken">Cancels the case.</param>
    /// <returns>A task that checks every texel's four output channels.</returns>
    [Test]
    [Arguments(0x1903U, "27", "270000FF")]
    [Arguments(0x8227U, "2745", "274500FF")]
    [Arguments(0x1907U, "274590", "274590FF")]
    [Arguments(0x80E0U, "274590", "904527FF")]
    [Arguments(0x1908U, "2745908A", "2745908A")]
    [Arguments(0x80E1U, "2745908A", "9045278A")]
    [Arguments(0x1906U, "27", "00000027")]
    [Arguments(0x1909U, "27", "272727FF")]
    [Arguments(0x190AU, "2745", "27272745")]
    public async Task OpenGlTexels_ExpandToRedGreenBlueAlpha(uint identifier, string texelHexadecimal, string redGreenBlueAlphaHexadecimal, CancellationToken cancellationToken)
    {
        const int TexelCount = 9;
        cancellationToken.ThrowIfCancellationRequested();
        var format = KtxOpenGlFormats.Resolve(KtxOpenGlFormats.UnsignedByte, identifier, identifier);
        var texel = Convert.FromHexString(texelHexadecimal);
        var redGreenBlueAlpha = Convert.FromHexString(redGreenBlueAlphaHexadecimal);
        var source = new byte[TexelCount * texel.Length];
        var output = new byte[TexelCount * ImageSize.PixelBytes];
        for (var offset = 0; offset < source.Length; offset += texel.Length)
        {
            texel.AsSpan().CopyTo(source.AsSpan(offset));
        }

        KtxTexelRows.Convert(source, output, format, bigEndian: false);
        for (var offset = 0; offset < output.Length; offset += ImageSize.PixelBytes)
        {
            await Assert.That(output.AsSpan(offset, ImageSize.PixelBytes).SequenceEqual(redGreenBlueAlpha)).IsTrue();
        }
    }

    /// <summary>Checks the three saturated primary colors in packed Vulkan RGB565.</summary>
    /// <param name="cancellationToken">Cancels the case.</param>
    /// <returns>A task that checks the expanded pixel order and implicit alpha.</returns>
    [Test]
    public async Task VulkanRedGreenBlue565_ExpandsPackedFields(CancellationToken cancellationToken)
    {
        const uint RedGreenBlue565 = 4;
        cancellationToken.ThrowIfCancellationRequested();
        byte[] source = [0x00, 0xF8, 0xE0, 0x07, 0x1F, 0x00];
        byte[] expected = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255];
        var output = new byte[expected.Length];
        KtxTexelRows.Convert(source, output, KtxVulkanFormats.Resolve(RedGreenBlue565), bigEndian: false);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }
}
