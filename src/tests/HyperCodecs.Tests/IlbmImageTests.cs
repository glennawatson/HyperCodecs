// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Verifies IFF ILBM decoding through the raster entry points.</summary>
public sealed class IlbmImageTests
{
    /// <summary>The indexed fixture width, with padding in its final plane word.</summary>
    private const int IndexedWidth = 257;

    /// <summary>The indexed fixture height.</summary>
    private const int IndexedHeight = 193;

    /// <summary>The deep RGB fixture width, including one pixel beyond a plane word.</summary>
    private const int RedGreenBlueWidth = 17;

    /// <summary>The deep RGB fixture height.</summary>
    private const int RedGreenBlueHeight = 2;

    /// <summary>The pixel width of the one-word plane test cases.</summary>
    private const int SmallWidth = 2;

    /// <summary>The byte offset of the FORM length field.</summary>
    private const int FormLengthOffset = sizeof(uint);

    /// <summary>The alpha value of a fully visible pixel.</summary>
    private const byte Opaque = byte.MaxValue;

    /// <summary>Checks raw RGB and compressed indexed rasters against Netpbm output.</summary>
    /// <param name="name">The fixture filename.</param>
    /// <param name="width">The encoded width.</param>
    /// <param name="height">The encoded height.</param>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("image-ilbm-indexed.lbm", IndexedWidth, IndexedHeight)]
    [Arguments("image-ilbm-rgb.lbm", RedGreenBlueWidth, RedGreenBlueHeight)]
    public async Task Decode_NetpbmFixture_MatchesExpectedPixels(string name, int width, int height, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(source, output, cancellationToken);
        await Assert.That(size).IsEqualTo(new(width, height));
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Checks that literal, repeat and no-operation runs are decoded independently for each plane.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MaskPlaneWithByteRuns_PreservesColorsAndAppliesAlpha()
    {
        byte[] header = [0, SmallWidth, 0, 1, 0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 1, 1, 0, SmallWidth, 0, 1];
        byte[] body = [0x80, 0xFF, 0xFF, 0x01, 0x80, 0x00, 0x80];
        byte[] expected = [Opaque, Opaque, Opaque, Opaque, Opaque, Opaque, Opaque, 0];
        var source = CreateIlbm(header, [], [], body);
        var output = new byte[expected.Length];
        _ = ImageDecoders.Decode(source, output, CancellationToken.None);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that transparent pixels retain their palette colors.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TransparentIndex_PreservesStraightAlphaColor()
    {
        byte[] header = [0, SmallWidth, 0, 1, 0, 0, 0, 0, 1, 0x02, 0, 0, 0, 1, 1, 1, 0, SmallWidth, 0, 1];
        byte[] palette = [0x19, 0x25, 0x36, 0x41, 0x62, 0x73];
        byte[] expected = [0x19, 0x25, 0x36, Opaque, 0x41, 0x62, 0x73, 0];
        var output = new byte[expected.Length];
        _ = ImageDecoders.Decode(CreateIlbm(header, palette, [], [0x40, 0]), output, CancellationToken.None);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that the sixth plane selects half-intensity values from the base palette.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ExtraHalfBright_HalvesEachColorComponent()
    {
        byte[] header = [0, SmallWidth, 0, 1, 0, 0, 0, 0, 0x06, 0, 0, 0, 0, 0, 1, 1, 0, SmallWidth, 0, 1];
        byte[] palette = [0xFF, 0x7F, 0x10];
        byte[] expected = [0xFF, 0x7F, 0x10, Opaque, 0x7F, 0x3F, 0x08, Opaque];
        var output = new byte[expected.Length];
        _ = ImageDecoders.Decode(CreateIlbm(header, palette, [0, 0, 0, 0x80], [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x40, 0]), output, CancellationToken.None);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks HAM6 channel selection, component scaling and the first pixel of a new row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HoldAndModify6_ResetsTheHeldColorOnEachRow()
    {
        const int Width = 4;
        const int Height = 2;
        byte[] header = [0, Width, 0, Height, 0, 0, 0, 0, 0x06, 0, 0, 0, 0, 0, 1, 1, 0, Width, 0, Height];
        byte[] palette = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66];
        byte[] body = [0xC0, 0, 0x60, 0, 0x50, 0, 0x70, 0, 0x50, 0, 0x30, 0, 0x80, 0, 0, 0, 0, 0, 0, 0, 0x80, 0, 0, 0];
        byte[] expected =
        [
            0x44, 0x55, 0x66, Opaque, 0x44, 0x55, 0xFF, Opaque, 0xAA, 0x55, 0xFF, Opaque, 0xAA, 0xCC, 0xFF, Opaque,
            0x11, 0x22, 0x11, Opaque, 0x11, 0x22, 0x33, Opaque, 0x11, 0x22, 0x33, Opaque, 0x11, 0x22, 0x33, Opaque,
        ];
        var output = new byte[expected.Length];
        _ = ImageDecoders.Decode(CreateIlbm(header, palette, [0, 0, 0x08, 0], body), output, CancellationToken.None);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that HAM8 preserves the low two bits of a modified component.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HoldAndModify8_PreservesLowColorBits()
    {
        byte[] header = [0, SmallWidth, 0, 1, 0, 0, 0, 0, 0x08, 0, 0, 0, 0, 0, 1, 1, 0, SmallWidth, 0, 1];
        byte[] palette = [0, 0, 0, 0x08, 0x09, 0x07];
        byte[] body = [0x80, 0, 0x40, 0, 0, 0, 0x40, 0, 0, 0, 0x40, 0, 0x40, 0, 0, 0];
        byte[] expected = [0x08, 0x09, 0x07, Opaque, 0x08, 0x09, 0xAB, Opaque];
        var output = new byte[expected.Length];
        _ = ImageDecoders.Decode(CreateIlbm(header, palette, [0, 0, 0x08, 0], body), output, CancellationToken.None);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that a matching interior pixel stays opaque when disconnected from the border.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Lasso_MakesOnlyBorderConnectedBackgroundTransparent()
    {
        const int Width = 5;
        const int Center = 2;
        const int Alpha = ImageSize.PixelBytes - 1;
        byte[] header = [0, Width, 0, Width, 0, 0, 0, 0, 1, 0x03, 0, 0, 0, 0, 1, 1, 0, Width, 0, Width];
        byte[] body = [0x00, 0, 0x70, 0, 0x50, 0, 0x70, 0, 0x00, 0];
        var output = new byte[new ImageSize(Width, Width).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(CreateIlbm(header, [], [], body), output, CancellationToken.None);
        await Assert.That(output[Alpha]).IsEqualTo((byte)0);
        await Assert.That(output[(((Center * Width) + Center) * ImageSize.PixelBytes) + Alpha]).IsEqualTo(Opaque);
        await Assert.That(output[^1]).IsEqualTo((byte)0);
    }

    /// <summary>Rejects encoded runs longer than one word-aligned plane row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ByteRunCrossesPlaneBoundary_Throws()
    {
        byte[] header = [0, SmallWidth, 0, 1, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 1, 1, 0, SmallWidth, 0, 1];
        var source = CreateIlbm(header, [], [], [0xFE, 0xFF]);
        var output = new byte[new ImageSize(SmallWidth, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a chunk whose required padding lies outside the declared FORM.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ChunkPaddingOutsideForm_Throws()
    {
        byte[] header = [0, 1, 0, 1, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 1, 1, 0, 1, 0, 1];
        var source = CreateIlbm(header, [], [], [1, 0, 0]);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(FormLengthOffset), source.Length - sizeof(ulong) - 1);
        await Assert.That(() => ImageDecoders.GetSize(source, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Checks many small ByteRun1 bodies whose first repeat cannot fit inside a plane word.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BoundedMalformedByteRunInputs_Throws()
    {
        const int Trials = 64;
        const int RepeatStart = 0x81;
        const int OverlongRepeatEnd = 0xFF;
        const int BodyLength = 12;
        const int Seed = 829;
        byte[] header = [0, SmallWidth, 0, 1, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 1, 1, 0, SmallWidth, 0, 1];
        var random = new SeededRandom(Seed);
        var output = new byte[new ImageSize(SmallWidth, 1).RedGreenBlueAlphaByteCount];
        var body = new byte[BodyLength];
        for (var trial = 0; trial < Trials; trial++)
        {
            random.NextBytes(body);
            body[0] = (byte)random.Next(RepeatStart, OverlongRepeatEnd);
            var source = CreateIlbm(header, [], [], body);
            await Assert.That(() => ImageDecoders.Decode(source, output, CancellationToken.None)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Writes a FORM containing the bitmap and optional display properties.</summary>
    /// <param name="header">The BMHD payload.</param>
    /// <param name="palette">The CMAP payload, or empty to omit it.</param>
    /// <param name="mode">The CAMG payload, or empty to omit it.</param>
    /// <param name="body">The raster payload.</param>
    /// <returns>The encoded IFF bytes.</returns>
    private static byte[] CreateIlbm(ReadOnlySpan<byte> header, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> mode, ReadOnlySpan<byte> body)
    {
        using var stream = new MemoryStream();
        stream.Write("FORM\0\0\0\0ILBM"u8);
        WriteChunk(stream, "BMHD"u8, header);
        if (!palette.IsEmpty)
        {
            WriteChunk(stream, "CMAP"u8, palette);
        }

        if (!mode.IsEmpty)
        {
            WriteChunk(stream, "CAMG"u8, mode);
        }

        WriteChunk(stream, "BODY"u8, body);
        var result = stream.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(FormLengthOffset), result.Length - sizeof(ulong));
        return result;
    }

    /// <summary>Writes a chunk with a big-endian length and even-byte alignment.</summary>
    /// <param name="stream">The test FORM in progress.</param>
    /// <param name="type">The chunk's four ASCII identifier bytes.</param>
    /// <param name="payload">The chunk contents before padding.</param>
    private static void WriteChunk(MemoryStream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        Span<byte> length = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteInt32BigEndian(length, payload.Length);
        stream.Write(type);
        stream.Write(length);
        stream.Write(payload);
        if ((payload.Length & 1) != 0)
        {
            stream.WriteByte(0);
        }
    }
}
