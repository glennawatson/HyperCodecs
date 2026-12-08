// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks selection of JPX colour declarations and the ICC conversion of colour with opacity.</summary>
public sealed class Jpeg2000JpxColorTests
{
    /// <summary>One more component than the native path supports.</summary>
    private const int ManyComponents = Jpeg2000Header.MaximumNativeComponents + 1;

    /// <summary>The number of pixels in the ICC test images.</summary>
    private const int Pixels = 3;

    /// <summary>The number of channels of colour and opacity.</summary>
    private const int ColorAndOpacity = 4;

    /// <summary>Gets the enumerated sRGB declaration with the lowest precedence.</summary>
    private static ReadOnlySpan<byte> Srgb => [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Srgb];

    /// <summary>Gets a vendor declaration with the highest precedence.</summary>
    private static ReadOnlySpan<byte> Vendor => [(byte)Jpeg2000ColorMethod.Vendor, 1, 0, 1, 0x2, 0x3, 0x4, 0x5, 0x6, 0x7, 0x8, 0x9, 0xA, 0xB, 0xC, 0xD, 0xE, 0xF, 0x10, 0x11];

    /// <summary>Rejects a JPX file with more components than RGBA decoding supports.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_MoreThanTheNativeComponents_Throws(CancellationToken token)
    {
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(new int[ManyComponents], new(1, 1), new(1, 1), ManyComponents, token);
        var file = JpxMetadataInput.Wrap(raw, Box("colr", Srgb), [], []);

        await Assert.That(() => ImageDecoders.Load(file, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an enumerated space whose colour count does not match the codestream.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_ColorSpaceWithTooFewComponents_Throws(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var file = JpxMetadataInput.Wrap(raw, Box("colr", Srgb), [], []);

        await Assert.That(() => ImageDecoders.Load(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Skips unrenderable and lower-precedence declarations in favour of the best supported one.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_UnsupportedAndEqualPrecedenceDeclarations_AreSkipped(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false), new(Jpeg2000SamplePrecision.ByteBits, false), new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var unsupported = Jp2IccInput.ColorSpecification(IccLookupTestInput.Create(wide: true, lab: false));
        unsupported[1] = 0x2;
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, Vendor);
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, unsupported);
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, Srgb);
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, Srgb);

        var image = ImageDecoders.Load(JpxMetadataInput.Wrap(raw, defaults.WrittenSpan, [], []), token);

        await Assert.That(image.Size).IsEqualTo(new(1, 1));
    }

    /// <summary>Applies a matrix profile to colour with straight and premultiplied opacity.</summary>
    /// <param name="premultiplied">Whether the opacity is associated.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Load_MatrixProfileWithOpacity_KeepsTheOpacity(bool premultiplied, CancellationToken token)
    {
        var specification = Jp2IccInput.ColorSpecification(IccRenderingTestProfile.CreateMatrix(token));
        var opacity = premultiplied ? (byte)Jpeg2000ChannelKind.PremultipliedOpacity : (byte)Jpeg2000ChannelKind.Opacity;
        byte[] definition = [0, ColorAndOpacity, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 0x2, 0, 0x2, 0, 0, 0, 0x3, 0, 0x3, 0, opacity, 0, 0];
        var file = Wrap(PixelsWithOpacity(token), specification, definition);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Pixels.Span[ColorAndOpacity - 1]).IsEqualTo(byte.MaxValue);
        await Assert.That(image.Pixels.Span[ColorAndOpacity + ColorAndOpacity - 1]).IsEqualTo(0x80);
        await Assert.That(image.Pixels.Span[(0x2 * ColorAndOpacity) + ColorAndOpacity - 1]).IsEqualTo(0);
    }

    /// <summary>Applies a four-channel lookup profile to colour without opacity.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_LookupProfileWithoutOpacity_IsOpaque(CancellationToken token)
    {
        var specification = Jp2IccInput.ColorSpecification(IccLookupTestInput.Create(wide: true, lab: true));
        specification[0] = (byte)Jpeg2000ColorMethod.AnyIcc;
        var writer = new ArrayBufferWriter<byte>();
        var layout = new Jpeg2000PackedLayout(new(Pixels, 1), ColorAndOpacity, Jpeg2000SamplePrecision.ByteBits);
        Jpeg2000Encoder.EncodePackedCodestream(new byte[Pixels * ColorAndOpacity], layout, Jpeg2000EncodingOptions.Default, writer, token);
        var file = Wrap(writer.WrittenSpan.ToArray(), specification, []);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Pixels.Span[ColorAndOpacity - 1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Encodes three pixels of grey colour with full, half and no opacity.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The raw codestream.</returns>
    private static byte[] PixelsWithOpacity(CancellationToken token)
    {
        byte[] samples = [0x40, 0x40, 0x40, byte.MaxValue, 0x20, 0x20, 0x20, 0x80, 0x10, 0x10, 0x10, 0];
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(samples, new(new(Pixels, 1), ColorAndOpacity, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Wraps a codestream with a colour specification and optional channel definitions.</summary>
    /// <param name="codestream">The raw codestream.</param>
    /// <param name="specification">The colour box payload.</param>
    /// <param name="definition">The channel definition payload, or empty.</param>
    /// <returns>The JPX file.</returns>
    private static byte[] Wrap(byte[] codestream, byte[] specification, byte[] definition)
    {
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, specification);
        if (definition.Length != 0)
        {
            Jp2OpacityInput.WriteBox(defaults, "cdef"u8, definition);
        }

        return JpxMetadataInput.Wrap(codestream, defaults.WrittenSpan, [], []);
    }

    /// <summary>Writes one box.</summary>
    /// <param name="type">The four-character type.</param>
    /// <param name="payload">The contents.</param>
    /// <returns>The complete box.</returns>
    private static byte[] Box(string type, ReadOnlySpan<byte> payload)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(writer, System.Text.Encoding.ASCII.GetBytes(type), payload);
        return writer.WrittenSpan.ToArray();
    }
}
