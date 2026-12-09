// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that malformed TGA extension areas are rejected.</summary>
public sealed class TgaFooterTests
{
    /// <summary>A true-colour image of two 32-bit pixels, without a footer.</summary>
    private const string Image = "0000020000000000000000000200010020282010408030200000";

    /// <summary>The width of the image.</summary>
    private const int TwoPixels = 0x02;

    /// <summary>The length of the TGA 2.0 footer.</summary>
    private const int FooterLength = 26;

    /// <summary>The length of the standard extension fields.</summary>
    private const int ExtensionLength = 495;

    /// <summary>Rejects an extension that is shorter than the standard fields or declares a length it does not have.</summary>
    /// <param name="available">The number of extension bytes before the footer.</param>
    /// <param name="declared">The length written in the extension.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(10, 10)]
    [Arguments(ExtensionLength - 1, ExtensionLength)]
    [Arguments(ExtensionLength, ExtensionLength - 1)]
    [Arguments(ExtensionLength, ExtensionLength + 1)]
    public async Task Decode_BadExtensionArea_Throws(int available, int declared, CancellationToken cancellationToken)
    {
        var image = Convert.FromHexString(Image);
        var source = new byte[image.Length + available + FooterLength];
        image.CopyTo(source, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(image.Length), (ushort)declared);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(^FooterLength), (uint)image.Length);
        "TRUEVISION-XFILE.\0"u8.CopyTo(source.AsSpan(^(FooterLength - (sizeof(ulong)))));
        var output = new byte[new ImageSize(TwoPixels, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }
}
