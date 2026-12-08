// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using HyperCodecs.Images;
using HyperCodecs.Images.Eps;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks the vector block decoder for eight-bit preview samples.</summary>
public sealed class EpsGray8Tests
{
    /// <summary>The number of output bytes for one block.</summary>
    private const int BlockBytes = EpsGray8.PixelsPerBlock * ImageSize.PixelBytes;

    /// <summary>Gets sixteen valid digits.</summary>
    private static ReadOnlySpan<byte> Digits => "00FF10ef7A80c3D9"u8;

    /// <summary>Declines a block when vectors are off, the text is short, or a character is not a digit.</summary>
    /// <param name="text">The preview text.</param>
    /// <param name="vectorized">Whether vector hardware is on.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00FF10ef7A80c3D9", false)]
    [Arguments("00FF10ef7A80c3D", true)]
    [Arguments("00FF10ef7A80c3DG", true)]
    [Arguments("00FF10ef7A80c3D/", true)]
    [Arguments("00FF10ef7A80c3D:", true)]
    [Arguments("00FF10ef7A80c3D@", true)]
    public async Task TryDecode_CannotDecodeABlock_ReturnsFalseAndKeepsTheText(string text, bool vectorized)
    {
        var bytes = Encoding.ASCII.GetBytes(text);

        var decoded = Decode(bytes, new byte[BlockBytes], vectorized, out var remaining);

        await Assert.That(decoded).IsFalse();
        await Assert.That(remaining).IsEqualTo(bytes.Length);
    }

    /// <summary>Decodes eight inverted gray pixels with full opacity.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryDecode_SixteenDigits_WritesEightPixels()
    {
        byte[] expected =
        [
            0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0xEF, 0xEF, 0xEF, 0xFF, 0x10, 0x10, 0x10, 0xFF,
            0x85, 0x85, 0x85, 0xFF, 0x7F, 0x7F, 0x7F, 0xFF, 0x3C, 0x3C, 0x3C, 0xFF, 0x26, 0x26, 0x26, 0xFF,
        ];
        var destination = new byte[BlockBytes];

        var decoded = Decode(Digits.ToArray(), destination, vectorized: true, out var remaining);

        await Assert.That(decoded).IsTrue();
        await Assert.That(remaining).IsEqualTo(0);
        await Assert.That(destination).IsEquivalentTo(expected);
    }

    /// <summary>Runs one block decode and reports how much text is left.</summary>
    /// <param name="text">The preview text.</param>
    /// <param name="destination">The output block.</param>
    /// <param name="vectorized">Whether vector hardware is on.</param>
    /// <param name="remaining">The length of the text that was not consumed.</param>
    /// <returns>Whether a block was decoded.</returns>
    private static bool Decode(byte[] text, byte[] destination, bool vectorized, out int remaining)
    {
        ReadOnlySpan<byte> source = text;
        var decoded = EpsGray8.TryDecode(ref source, destination, vectorized);
        remaining = source.Length;
        return decoded;
    }
}
