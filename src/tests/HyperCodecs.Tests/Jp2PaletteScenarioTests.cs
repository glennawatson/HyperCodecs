// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Decodes palette images with alpha, premultiplication, signed indices and unused components.</summary>
public sealed class Jp2PaletteScenarioTests
{
    /// <summary>The descriptor of an unsigned eight-bit palette column.</summary>
    private const byte UnsignedColumn = 0x07;

    /// <summary>The descriptor of a signed eight-bit palette column.</summary>
    private const byte SignedColumn = 0x87;

    /// <summary>The number of palette columns of a colour and opacity palette.</summary>
    private const int Columns = 4;

    /// <summary>A precision that is narrower than a byte.</summary>
    private const int SevenBits = 7;

    /// <summary>The number of pixels of the index image.</summary>
    private const int Pixels = 2;

    /// <summary>The number of colour columns.</summary>
    private const int ColorColumns = 3;

    /// <summary>The straight opacity channel type.</summary>
    private const ushort Straight = 1;

    /// <summary>The premultiplied opacity channel type.</summary>
    private const ushort Premultiplied = 2;

    /// <summary>The half opacity of the premultiplied palette entry.</summary>
    private const byte HalfOpacity = 128;

    /// <summary>Gets the mapping of one index component to four palette columns.</summary>
    private static ReadOnlySpan<byte> RedGreenBlueAlphaMapping => [0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 1, 0x02, 0, 0, 1, 0x03];

    /// <summary>Decodes a straight-alpha palette image.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_StraightAlphaPalette_UsesThePaletteOpacity(CancellationToken token)
    {
        var palette = Palette(Columns, UnsignedColumn, [0x0A, 0x14, 0x1E, 0x28, 0x32, 0x3C, 0x46, 0x50]);
        var file = Jp2PaletteInput.Wrap(IndexImage(token), true, palette, RedGreenBlueAlphaMapping, Definition(Straight));

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Pixels.Span.SequenceEqual<byte>([0x0A, 0x14, 0x1E, 0x28, 0x32, 0x3C, 0x46, 0x50])).IsTrue();
    }

    /// <summary>Decodes a premultiplied palette image into straight alpha.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_PremultipliedAlphaPalette_RecoversTheStraightColor(CancellationToken token)
    {
        var palette = Palette(Columns, UnsignedColumn, [0x40, 0x20, 0x10, HalfOpacity, 0, 0, 0, byte.MaxValue]);
        var file = Jp2PaletteInput.Wrap(IndexImage(token), true, palette, RedGreenBlueAlphaMapping, Definition(Premultiplied));

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Pixels.Span[ColorColumns]).IsEqualTo(HalfOpacity);
        await Assert.That(image.Pixels.Span[Columns + ColorColumns]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects an opacity palette column that holds signed values.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_SignedOpacityColumn_Throws(CancellationToken token)
    {
        var palette = Palette(Columns, UnsignedColumn, [0x1, 0x2, 0x3, 0x4, 0x5, 0x6, 0x7, 0x8], SignedColumn);
        var file = Jp2PaletteInput.Wrap(IndexImage(token), true, palette, RedGreenBlueAlphaMapping, Definition(Straight));

        await Assert.That(() => ImageDecoders.Load(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes a palette image whose index component is signed.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_SignedIndexComponent_ClampsTheIndexToTheTable(CancellationToken token)
    {
        var codestream = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, true)], token);
        var file = Jp2PaletteInput.Wrap(codestream, true, Jp2PaletteInput.BuildBytePalette(Jpeg2000SamplePrecision.WordBits), Jp2PaletteInput.IndexedRedGreenBlue, []);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Size).IsEqualTo(new(1, 1));
    }

    /// <summary>Decodes a palette image that carries a component the mapping never uses.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_UnmappedComponent_IsIgnored(CancellationToken token)
    {
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        var codestream = JpxMetadataInput.Codestream([precision, precision], token);
        var file = Jp2PaletteInput.Wrap(codestream, true, Jp2PaletteInput.BuildBytePalette(1 << Jpeg2000SamplePrecision.ByteBits), Jp2PaletteInput.IndexedRedGreenBlue, []);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Size).IsEqualTo(new(1, 1));
    }

    /// <summary>Decodes palette images whose index components are not full eight-bit unsigned samples.</summary>
    /// <param name="bits">The precision of the index component.</param>
    /// <param name="signed">Whether the index component is signed.</param>
    /// <param name="extra">Whether a second, unmapped component follows.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SevenBits, false, false)]
    [Arguments(SevenBits, false, true)]
    [Arguments(Jpeg2000SamplePrecision.ByteBits, true, true)]
    public async Task Load_NarrowOrSignedIndexComponents_MapThroughThePalette(int bits, bool signed, bool extra, CancellationToken token)
    {
        var precisions = extra ? new[] { new Jpeg2000SamplePrecision(bits, signed), new(bits, false) } : [new(bits, signed)];
        var codestream = JpxMetadataInput.Codestream(precisions, token);
        var file = Jp2PaletteInput.Wrap(codestream, true, Jp2PaletteInput.BuildBytePalette(1 << SevenBits), Jp2PaletteInput.IndexedRedGreenBlue, []);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Size).IsEqualTo(new(1, 1));
    }

    /// <summary>Takes opacity from a transformed colour component that a second channel also maps directly.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_TransformedColorWithOpacityOnAColorComponent_DecodesWithoutError(CancellationToken token)
    {
        const byte Varied = 0x35;
        var pixels = new byte[Pixels * ColorColumns];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)(Varied * (index + 1));
        }

        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(pixels, new(new(Pixels, 1), ColorColumns, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, raw, token);
        var coded = raw.WrittenSpan.ToArray();
        Jpeg2000DecorrelationInput.SetTransform(coded, 1);
        byte[] mapping = [0, 0, 0, 0, 0, 1, 0, 0, 0, 0x2, 0, 0, 0, 0, 0, 0];
        var file = Jp2PaletteInput.Wrap(coded, true, Jp2PaletteInput.BuildBytePalette(1 << SevenBits), mapping, Jp2PaletteInput.StraightRedGreenBlueAlpha);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Size).IsEqualTo(new(Pixels, 1));
    }

    /// <summary>Maps opacity through the palette from a fourth component that the colour transform leaves alone.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_TransformedColorWithOpacityOnAFourthComponent_DecodesWithoutError(CancellationToken token)
    {
        const int Components = 4;
        const byte Varied = 0x35;
        var pixels = new byte[Pixels * Components];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)(Varied * (index + 1));
        }

        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(pixels, new(new(Pixels, 1), Components, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, raw, token);
        var coded = raw.WrittenSpan.ToArray();
        Jpeg2000DecorrelationInput.SetTransform(coded, 1);
        byte[] mapping = [0, 0, 0, 0, 0, 1, 0, 0, 0, 0x2, 0, 0, 0, 0x3, 1, 0x2];
        var file = Jp2PaletteInput.Wrap(coded, true, Jp2PaletteInput.BuildBytePalette(1 << SevenBits), mapping, Jp2PaletteInput.StraightRedGreenBlueAlpha);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Size).IsEqualTo(new(Pixels, 1));
    }

    /// <summary>Projects palette-mapped CIELab channels, which cannot be read as consecutive native samples.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_PalettedCieLab_DecodesThroughThePalette(CancellationToken token)
    {
        const byte CieLab = 14;
        var jp2 = Jp2PaletteInput.WrapColor(IndexImage(token), [1, 0, 0, 0, 0, 0, CieLab], Jp2PaletteInput.BuildBytePalette(1 << SevenBits), Jp2PaletteInput.IndexedRedGreenBlue, []);
        var type = jp2.AsSpan().IndexOf("ftyp"u8) + "ftyp"u8.Length;
        "jpx "u8.CopyTo(jp2.AsSpan(type));
        "jpx "u8.CopyTo(jp2.AsSpan(type + sizeof(uint) + sizeof(uint)));
        var requirements = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(requirements, "rreq"u8, [1, 0, 0, 0, 0, 0, 0]);
        var insertAt = type + sizeof(uint) + sizeof(uint) + sizeof(uint);
        var file = new byte[jp2.Length + requirements.WrittenCount];
        jp2.AsSpan(0, insertAt).CopyTo(file);
        requirements.WrittenSpan.CopyTo(file.AsSpan(insertAt));
        jp2.AsSpan(insertAt).CopyTo(file.AsSpan(insertAt + requirements.WrittenCount));

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Size).IsEqualTo(new(Pixels, 1));
    }

    /// <summary>Encodes two eight-bit palette indices.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The raw codestream.</returns>
    private static byte[] IndexImage(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream([0, 1], new(new(Pixels, 1), 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Builds a palette with two rows.</summary>
    /// <param name="columns">The column count.</param>
    /// <param name="descriptor">The bit depth descriptor of every column but the last.</param>
    /// <param name="rows">The values of both rows.</param>
    /// <param name="last">The descriptor of the last column, or zero to use the shared descriptor.</param>
    /// <returns>The PCLR payload.</returns>
    private static byte[] Palette(int columns, byte descriptor, byte[] rows, byte last = 0)
    {
        var payload = new byte[Jp2PaletteBoxes.HeaderBytes + columns + rows.Length];
        BinaryPrimitives.WriteUInt16BigEndian(payload, (ushort)(rows.Length / columns));
        payload[sizeof(ushort)] = (byte)columns;
        payload.AsSpan(Jp2PaletteBoxes.HeaderBytes, columns).Fill(descriptor);
        if (last != 0)
        {
            payload[Jp2PaletteBoxes.HeaderBytes + columns - 1] = last;
        }

        rows.CopyTo(payload, Jp2PaletteBoxes.HeaderBytes + columns);
        return payload;
    }

    /// <summary>Builds a channel definition for four colour and opacity channels.</summary>
    /// <param name="opacityType">The type of the fourth channel.</param>
    /// <returns>The CDEF payload.</returns>
    private static byte[] Definition(ushort opacityType)
    {
        ushort[] fields = [0, 0, 1, 1, 0, 0x2, 0x2, 0, 0x3, 0x3, opacityType, 0];
        var payload = new byte[sizeof(ushort) + (fields.Length * sizeof(ushort))];
        BinaryPrimitives.WriteUInt16BigEndian(payload, Columns);
        for (var index = 0; index < fields.Length; index++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(sizeof(ushort) + (index * sizeof(ushort))), fields[index]);
        }

        return payload;
    }
}
