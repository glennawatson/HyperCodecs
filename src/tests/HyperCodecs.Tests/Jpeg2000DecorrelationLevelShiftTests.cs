// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the level shift of tiles that declare a reconstructed depth but no array transform.</summary>
public sealed class Jpeg2000DecorrelationLevelShiftTests
{
    /// <summary>The descriptor of an unsigned eight-bit component.</summary>
    private const byte UnsignedByte = 0x07;

    /// <summary>The descriptor of a signed eight-bit component.</summary>
    private const byte SignedByte = 0x87;

    /// <summary>The offset of the multiple component transform flag from the start of the COD marker.</summary>
    private const int CodingTransformOffset = 8;

    /// <summary>The number of samples.</summary>
    private const int Width = 3;

    /// <summary>The centre of an eight-bit range.</summary>
    private const int Midpoint = 128;

    /// <summary>Reconstructs untransformed tiles with signed and unsigned output.</summary>
    /// <param name="signed">Whether the declared output is signed.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DecodePlanar_NoArrayTransform_AppliesTheDeclaredLevelShift(bool signed, CancellationToken token)
    {
        var size = new ImageSize(Width, 1);
        int[] coded = signed ? [-0x5, 0, 0x14] : [0xA, Midpoint, 0xC8];
        var raw = signed ? Jpeg2000DecorrelationInput.EncodeSigned(coded, size, size, 1, token) : EncodeUnsigned(coded, token);
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepthOnly(markers, 1, signed ? SignedByte : UnsignedByte);
        var source = Jpeg2000DecorrelationInput.AddMain(raw, markers.WrittenSpan, false);
        source[source.AsSpan().IndexOf<byte>([0xFF, 0x52]) + CodingTransformOffset] = 0;
        var decoded = new int[coded.Length];

        _ = Jpeg2000Decoder.DecodePlanar(source, decoded, token);

        await Assert.That(decoded).IsEquivalentTo(coded);
    }

    /// <summary>Encodes unsigned eight-bit samples as one component.</summary>
    /// <param name="samples">The sample values.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The raw codestream.</returns>
    private static byte[] EncodeUnsigned(int[] samples, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        var bytes = Array.ConvertAll(samples, static value => (byte)value);
        Jpeg2000Encoder.EncodePackedCodestream(bytes, new(new(Width, 1), 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, writer, token);
        return writer.WrittenSpan.ToArray();
    }
}
