// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Ktx;

namespace HyperCodecs.Tests;

/// <summary>Checks how KTX Vulkan and OpenGL format identifiers map to texel layouts.</summary>
public sealed class KtxFormatTests
{
    /// <summary>Resolves the Vulkan formats that the decoder supports.</summary>
    /// <param name="format">The Vulkan format.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x02U)]
    [Arguments(0x03U)]
    [Arguments(0x04U)]
    [Arguments(0x05U)]
    [Arguments(0x06U)]
    [Arguments(0x07U)]
    [Arguments(0x08U)]
    [Arguments(0x09U)]
    [Arguments(0x0FU)]
    [Arguments(0x2BU)]
    [Arguments(0x33U)]
    [Arguments(0x39U)]
    [Arguments(0x46U)]
    [Arguments(0x4DU)]
    [Arguments(0x54U)]
    [Arguments(0x5BU)]
    [Arguments(0x83U)]
    [Arguments(0x84U)]
    [Arguments(0x85U)]
    [Arguments(0x86U)]
    [Arguments(0x87U)]
    [Arguments(0x88U)]
    [Arguments(0x89U)]
    [Arguments(0x8AU)]
    [Arguments(0x8BU)]
    [Arguments(0x8CU)]
    [Arguments(0x8DU)]
    [Arguments(0x8EU)]
    [Arguments(0x91U)]
    [Arguments(0x92U)]
    public async Task ResolveVulkan_SupportedFormat_ReturnsLayout(uint format) =>
        await Assert.That(KtxVulkanFormats.Resolve(format)).IsNotEqualTo(default(KtxPixelFormat));

    /// <summary>Rejects Vulkan formats that are undefined or not supported.</summary>
    /// <param name="format">The Vulkan format.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00U)]
    [Arguments(0x01U)]
    [Arguments(0x0AU)]
    [Arguments(0x3AU)]
    [Arguments(0x47U)]
    [Arguments(0x62U)]
    [Arguments(0x8FU)]
    [Arguments(0x95U)]
    public async Task ResolveVulkan_UnsupportedFormat_Throws(uint format) =>
        await Assert.That(() => KtxVulkanFormats.Resolve(format)).Throws<NotSupportedException>();

    /// <summary>Resolves the OpenGL formats that the decoder supports.</summary>
    /// <param name="type">The transfer type.</param>
    /// <param name="components">The component format.</param>
    /// <param name="internalFormat">The internal format.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x1401U, 0x1903U, 0x8229U)]
    [Arguments(0x1401U, 0x8227U, 0x822BU)]
    [Arguments(0x1401U, 0x1907U, 0x8051U)]
    [Arguments(0x1401U, 0x80E0U, 0x8051U)]
    [Arguments(0x1401U, 0x1908U, 0x8058U)]
    [Arguments(0x1401U, 0x80E1U, 0x8058U)]
    [Arguments(0x1401U, 0x1906U, 0x803CU)]
    [Arguments(0x1401U, 0x1909U, 0x8040U)]
    [Arguments(0x1401U, 0x190AU, 0x8045U)]
    [Arguments(0x1403U, 0x1908U, 0x805BU)]
    [Arguments(0x8363U, 0x1907U, 0x8D62U)]
    [Arguments(0x8364U, 0x1907U, 0x8D62U)]
    [Arguments(0x8033U, 0x1908U, 0x8056U)]
    [Arguments(0x8365U, 0x1908U, 0x8056U)]
    [Arguments(0x8034U, 0x80E1U, 0x8057U)]
    [Arguments(0x8366U, 0x1908U, 0x8059U)]
    [Arguments(0U, 0U, 0x83F0U)]
    [Arguments(0U, 0U, 0x8C4CU)]
    [Arguments(0U, 0U, 0x83F1U)]
    [Arguments(0U, 0U, 0x8C4DU)]
    [Arguments(0U, 0U, 0x83F2U)]
    [Arguments(0U, 0U, 0x8C4EU)]
    [Arguments(0U, 0U, 0x83F3U)]
    [Arguments(0U, 0U, 0x8C4FU)]
    [Arguments(0U, 0U, 0x8DBBU)]
    [Arguments(0U, 0U, 0x8DBCU)]
    [Arguments(0U, 0U, 0x8DBDU)]
    [Arguments(0U, 0U, 0x8DBEU)]
    [Arguments(0U, 0U, 0x8E8CU)]
    [Arguments(0U, 0U, 0x8E8DU)]
    public async Task ResolveOpenGl_SupportedFormat_ReturnsLayout(uint type, uint components, uint internalFormat) =>
        await Assert.That(KtxOpenGlFormats.Resolve(type, components, internalFormat)).IsNotEqualTo(default(KtxPixelFormat));

    /// <summary>Rejects OpenGL formats that are incomplete or not supported.</summary>
    /// <param name="type">The transfer type.</param>
    /// <param name="components">The component format.</param>
    /// <param name="internalFormat">The internal format.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 0x1908U, 0x8058U)]
    [Arguments(0x1401U, 0U, 0x8058U)]
    [Arguments(0x1401U, 0x1908U, 0U)]
    [Arguments(0x1401U, 0x1234U, 0x8058U)]
    [Arguments(0x8363U + 0x100U, 0x1907U, 0x8D62U)]
    [Arguments(0x8363U, 0x1906U, 0x8D62U)]
    [Arguments(0x8033U + 0x100U, 0x1908U, 0x8056U)]
    [Arguments(0U, 0U, 0x1234U)]
    public async Task ResolveOpenGl_UnsupportedFormat_Throws(uint type, uint components, uint internalFormat)
    {
        var rejected = false;
        try
        {
            _ = KtxOpenGlFormats.Resolve(type, components, internalFormat);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            rejected = true;
        }

        await Assert.That(rejected).IsTrue();
    }
}
