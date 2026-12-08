// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks colour declarations in JPH files, which use any ICC and parameterized colour methods.</summary>
public sealed class Jpeg2000JphColorTests
{
    /// <summary>The position of the major brand.</summary>
    private const int MajorBrand = 20;

    /// <summary>The position of the first compatibility brand.</summary>
    private const int CompatibleBrand = 28;

    /// <summary>The any-ICC colour method.</summary>
    private const byte AnyIcc = 3;

    /// <summary>The parameterized colour method.</summary>
    private const byte Parameterized = 5;

    /// <summary>The BT.709 primaries code.</summary>
    private const byte Primaries = 1;

    /// <summary>The sRGB transfer function code.</summary>
    private const byte Transfer = 13;

    /// <summary>The matrix coefficients code that has no JP2 equivalent.</summary>
    private const byte UnknownMatrix = 9;

    /// <summary>The flag that marks full-range samples.</summary>
    private const byte FullRange = 0x80;

    /// <summary>Renders a JPH file whose any-ICC profile is an XYZ-connected grayscale profile.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_JphGrayIccProfile_Renders(CancellationToken token)
    {
        var file = Wrap([AnyIcc, 0, 0, .. IccRenderingTestProfile.CreateGray(lab: false)], token);
        var pixels = new byte[ImageSize.PixelBytes];

        var size = ImageDecoders.Decode(file, pixels, token);

        await Assert.That(size).IsEqualTo(new(1, 1));
    }

    /// <summary>Rejects a JPH any-ICC profile that uses the Lab connection space.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_JphLabIccProfile_Throws(CancellationToken token)
    {
        var file = Wrap([AnyIcc, 0, 0, .. IccRenderingTestProfile.CreateGray(lab: true)], token);

        var pixels = new byte[ImageSize.PixelBytes];

        await Assert.That(() => ImageDecoders.Decode(file, pixels, token)).Throws<NotSupportedException>();
    }

    /// <summary>Maps an sRGB-based parameterized declaration with an unrelated matrix to no supported space.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_JphParameterizedUnknownMatrix_IsNotSupported(CancellationToken token)
    {
        var file = Wrap([Parameterized, 0, 0, 0, Primaries, 0, Transfer, 0, UnknownMatrix, FullRange], token);
        var pixels = new byte[ImageSize.PixelBytes];

        await Assert.That(() => ImageDecoders.Decode(file, pixels, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a parameterized declaration whose parameters are the wrong length.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_JphParameterizedWrongLength_RejectsData(CancellationToken token)
    {
        var file = Wrap([Parameterized, 0, 0, 0, Primaries, 0, Transfer], token);
        var pixels = new byte[ImageSize.PixelBytes];

        await Assert.That(() => ImageDecoders.Decode(file, pixels, token)).Throws<InvalidDataException>();
    }

    /// <summary>Wraps a one-pixel HT grayscale codestream as a JPH file.</summary>
    /// <param name="color">The colour specification box payload.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The file.</returns>
    private static byte[] Wrap(byte[] color, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { HighThroughput = true };
        Jpeg2000Encoder.EncodePackedCodestream([1], new(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits), options, writer, token);
        var file = Jp2PaletteInput.WrapColor(writer.WrittenSpan, color, [], [], []);
        "jph "u8.CopyTo(file.AsSpan(MajorBrand));
        "jph "u8.CopyTo(file.AsSpan(CompatibleBrand));
        return file;
    }
}
