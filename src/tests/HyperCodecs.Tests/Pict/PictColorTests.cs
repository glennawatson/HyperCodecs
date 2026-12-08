// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images.Pict;
using static HyperCodecs.Tests.Pict.PictTestFile;

namespace HyperCodecs.Tests.Pict;

/// <summary>Checks the QuickDraw color conversions.</summary>
public sealed class PictColorTests
{
    /// <summary>The red sample of the native-order test pixel.</summary>
    private const byte Red = 0x11;

    /// <summary>The green sample of the native-order test pixel.</summary>
    private const byte Green = 0x22;

    /// <summary>The blue sample of the native-order test pixel.</summary>
    private const byte Blue = 0x33;

    /// <summary>The alpha sample of the native-order test pixel.</summary>
    private const byte Alpha = 0x44;

    /// <summary>Gets the bytes of the native-order test pixel as they sit in memory.</summary>
    private static byte[] Expected => [Red, Green, Blue, Alpha];

    /// <summary>Converts each original system color constant.</summary>
    /// <param name="constant">The QuickDraw color constant.</param>
    /// <param name="expected">The expected pixel.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x1EU, WhitePixel)]
    [Arguments(0x21U, BlackPixel)]
    [Arguments(0x45U, 0xFF00FFFFU)]
    [Arguments(0x89U, 0xFFFF00FFU)]
    [Arguments(0xCDU, RedPixel)]
    [Arguments(0x111U, 0xFFFFFF00U)]
    [Arguments(0x155U, GreenPixel)]
    [Arguments(0x199U, BluePixel)]
    public async Task FromQuickDraw_SystemColor_ReturnsTheOpaquePixel(uint constant, uint expected) =>
        await Assert.That(PictColor.FromQuickDraw(constant)).IsEqualTo(expected);

    /// <summary>Refuses a value that is not a system color, including values next to a system color.</summary>
    /// <param name="constant">The value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(0x1FU)]
    [Arguments(0x20U)]
    [Arguments(0x22U)]
    [Arguments(0x44U)]
    [Arguments(0x46U)]
    [Arguments(0x88U)]
    [Arguments(0x8AU)]
    [Arguments(0xCCU)]
    [Arguments(0xCEU)]
    [Arguments(0x110U)]
    [Arguments(0x112U)]
    [Arguments(0x154U)]
    [Arguments(0x156U)]
    [Arguments(0x198U)]
    [Arguments(0x19AU)]
    [Arguments(uint.MaxValue)]
    public async Task FromQuickDraw_UnknownValue_ThrowsNotSupported(uint constant) =>
        await Assert.That(() => PictColor.FromQuickDraw(constant)).Throws<NotSupportedException>();

    /// <summary>Expands five-bit channels to eight bits by repeating the top bits.</summary>
    /// <param name="pixel">The RGB555 word.</param>
    /// <param name="expected">The expected pixel.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((ushort)0x7C00, RedPixel)]
    [Arguments((ushort)0x03E0, GreenPixel)]
    [Arguments((ushort)0x001F, BluePixel)]
    [Arguments((ushort)0x7FFF, WhitePixel)]
    [Arguments((ushort)0x0000, BlackPixel)]
    [Arguments((ushort)0xFFFF, WhitePixel)]
    public async Task FromRedGreenBlue555_Word_ExpandsEachChannel(ushort pixel, uint expected) =>
        await Assert.That(PictColor.FromRedGreenBlue555(pixel)).IsEqualTo(expected);

    /// <summary>Stores the bytes of a pixel as red, green, blue and alpha in memory.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToNative_Pixel_PlacesRedFirstInMemory()
    {
        var native = PictColor.ToNative(PictColor.Pack(Red, Green, Blue, Alpha));
        var bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<uint>(in native)).ToArray();

        await Assert.That(bytes).IsEquivalentTo(Expected);
    }
}
