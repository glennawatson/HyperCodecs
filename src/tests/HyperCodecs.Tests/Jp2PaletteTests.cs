// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies JP2 palette rows, component mappings and their interaction with CDEF.</summary>
public sealed class Jp2PaletteTests
{
    /// <summary>The released reversible grayscale codestream used as a source of indices.</summary>
    private const string Gray = "image-jpeg2000.j2k";

    /// <summary>The blue byte offset in an RGBA pixel.</summary>
    private const int Blue = 2;

    /// <summary>The opacity byte offset in an RGBA pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The number of entries in the mixed-precision sample.</summary>
    private const int MixedEntries = 3;

    /// <summary>Expands one source index into three colours, including a direct channel when requested.</summary>
    /// <param name="mixed">Whether the same source is also used directly.</param>
    /// <param name="lossy">Whether the indices are reconstructed by the irreversible path.</param>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>A task that completes after comparing every output pixel.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task Decode_ExpandsPaletteIntoRedGreenBlue(bool mixed, bool lossy, CancellationToken token)
    {
        var source = await LoadFixtureAsync(token);
        if (lossy)
        {
            source = Jpeg2000IrreversibleInput.Build(source, 1, token);
        }

        var raw = ImageDecoders.Load(source, token);
        var indexed = mixed ? Jp2PaletteInput.BuildMixedRedGreenBlue(source) : Jp2PaletteInput.BuildRedGreenBlue(source);
        var decoded = ImageDecoders.Load(indexed, token);
        await Assert.That(decoded.Size).IsEqualTo(raw.Size);
        await Assert.That(MatchesBytePalette(raw.Pixels.Span, decoded.Pixels.Span, mixed)).IsTrue();
    }

    /// <summary>Looks up opacity using red after, not before, the codestream colour transform.</summary>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>A task that completes after comparing the transformed colors and mapped opacity.</returns>
    [Test]
    public async Task Decode_InvertsRedGreenBlueTransformBeforeAnOpacityLookup(CancellationToken token)
    {
        const string Fixture = "image-jpeg2000-color.jp2";
        const int TransformField = sizeof(uint) + sizeof(uint);
        var fixture = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture), token);
        var raw = Jp2Boxes.GetCodestream(fixture, token).ToArray();
        var layout = Jpeg2000Header.ReadSize(raw);
        raw[Jpeg2000PrecinctInput.FindCoding(raw, layout.Position) + TransformField] = 1;
        var direct = ImageDecoders.Load(raw, token);
        var table = Jp2PaletteInput.BuildBytePalette(byte.MaxValue + 1);
        ReadOnlySpan<byte> mapping = [0, 0, 0, 0, 0, 1, 0, 0, 0, 0x02, 0, 0, 0, 0, 1, 0x02];
        var encoded = Jp2PaletteInput.Wrap(raw, true, table, mapping, Jp2PaletteInput.StraightRedGreenBlueAlpha);
        var decoded = ImageDecoders.Load(encoded, token);
        await Assert.That(MatchesTransformedOpacity(direct.Pixels.Span, decoded.Pixels.Span)).IsTrue();
    }

    /// <summary>Clips the index to the last row and supports the full 1024-entry table.</summary>
    /// <param name="precision">The number of bits in the index component.</param>
    /// <param name="entryCount">The number of entries in the palette.</param>
    /// <param name="expected">The packed colour after the level shift and index clamp.</param>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>A task that completes after comparing every output pixel.</returns>
    [Test]
    [Arguments(8, 2, 0xFFFE0001U)]
    [Arguments(10, 1024, 0xFFFD0200U)]
    public async Task Decode_EmptyTileSelectsTheShiftedIndex(int precision, int entryCount, uint expected, CancellationToken token)
    {
        var input = await LoadFixtureAsync(token);
        var source = MakeEmptyTile(input, precision, token);
        var palette = Jp2PaletteInput.BuildBytePalette(entryCount);
        var encoded = Jp2PaletteInput.Wrap(source, true, palette, Jp2PaletteInput.IndexedRedGreenBlue, []);
        var image = ImageDecoders.Load(encoded, token);
        await Assert.That(MatchesConstant(image.Pixels.Span, expected)).IsTrue();
    }

    /// <summary>Expands signed and wide palette values with zero padding and distinct precision per column.</summary>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>A task that completes after checking the three extrema.</returns>
    [Test]
    public async Task Compile_PaletteColumnsScaleFromTheirOwnNumericRanges(CancellationToken token)
    {
        byte[] data = [0, 0x03, 0x03, 0x89, 0x09, 0, 0x02, 0, 0, 0, 0, 0, 0, 0x02, 0, 1, 1, 0xFF, 0x03, 0xFF, 1];
        var actual = new uint[MixedEntries];
        uint[] expected = [0, 0x00FF8080U, 0x00FFFFFFU];
        CompileMixedPrecisionPalette(data, actual, token);
        await Assert.That(expected.AsSpan().SequenceEqual(actual)).IsTrue();
    }

    /// <summary>Uses CDEF to reorder the mapped channels, including direct and premultiplied opacity.</summary>
    /// <param name="premultiplied">Whether to divide stored colours by alpha to recover straight colour.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task that completes after comparing the composed pixels.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_DirectAndIndexedChannelsCanShareOneComponent(bool premultiplied, CancellationToken token)
    {
        var input = await LoadFixtureAsync(token);
        var source = MakeEmptyTile(input, Jpeg2000SamplePrecision.ByteBits, token);
        var mapped = MakeMixed(source, premultiplied);
        var decoded = ImageDecoders.Load(mapped, token);
        const uint Straight = 0x80408020U;
        const uint Recovered = 0x8080FF40U;
        await Assert.That(MatchesConstant(decoded.Pixels.Span, premultiplied ? Recovered : Straight)).IsTrue();
    }

    /// <summary>Rejects a signed opacity palette column rather than shifting its sign into alpha.</summary>
    /// <param name="token">Cancels fixture loading and validation.</param>
    /// <returns>A task that completes after verifying the invalid channel is rejected.</returns>
    [Test]
    public async Task Decode_RejectsSignedPaletteOpacity(CancellationToken token)
    {
        var raw = await LoadFixtureAsync(token);
        ReadOnlySpan<byte> palette = [0, 1, 0x04, 0x07, 0x07, 0x07, 0x87, 0, 0, 0, 0];
        byte[] mapping = [.. Jp2PaletteInput.IndexedRedGreenBlue, 0, 0, 1, 0x03];
        var encoded = Jp2PaletteInput.Wrap(raw, true, palette, mapping, Jp2PaletteInput.StraightRedGreenBlueAlpha);
        await Assert.That(() => ImageDecoders.Load(encoded, token)).Throws<InvalidDataException>();
    }

    /// <summary>Recovers the straight colour at native precision before rounding a mixed palette image.</summary>
    /// <param name="token">Cancels fixture loading and validation.</param>
    /// <returns>The exact colour and opacity comparison.</returns>
    [Test]
    public async Task Decode_WidePremultipliedColour_RoundsAfterUnassociation(CancellationToken token)
    {
        const int WidePrecision = 10;
        var input = await LoadFixtureAsync(token);
        var source = MakeEmptyTile(input, WidePrecision, token);
        var encoded = MakeMixed(source, true);
        var image = ImageDecoders.Load(encoded, token);
        await Assert.That(MatchesConstant(image.Pixels.Span, 0x8080FE40)).IsTrue();
    }

    /// <summary>Requires paired metadata and rejects mapping records with invalid references.</summary>
    /// <param name="paletteHex">The PCLR payload in hexadecimal.</param>
    /// <param name="mappingHex">The CMAP payload in hexadecimal.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task that completes after the malformed box is rejected.</returns>
    [Test]
    [Arguments("0001010700", "")]
    [Arguments("", "00000100")]
    [Arguments("0001010700", "0000010000")]
    [Arguments("0001010700", "00010100")]
    [Arguments("0001010700", "00000101")]
    [Arguments("0001010700", "00000001")]
    [Arguments("0001010700", "00000200")]
    [Arguments("000101080200", "00000100")]
    [Arguments("00010128000000000000", "00000100")]
    [Arguments("00010107", "00000100")]
    [Arguments("04010107", "00000100")]
    public async Task Decode_MalformedPaletteMetadataIsRejected(string paletteHex, string mappingHex, CancellationToken token)
    {
        var raw = await LoadFixtureAsync(token);
        var encoded = Jp2PaletteInput.Wrap(raw, false, Convert.FromHexString(paletteHex), Convert.FromHexString(mappingHex), []);
        await Assert.That(() => ImageDecoders.Load(encoded, token)).Throws<InvalidDataException>();
    }

    /// <summary>Mutates both mapping boxes while guarding the caller's destination.</summary>
    /// <param name="token">Cancels reading and decoding.</param>
    /// <returns>A task that completes after the CsCheck mutations.</returns>
    [Test]
    public async Task Decode_MutatedPaletteBoxesStayWithinOutput(CancellationToken token)
    {
        const int Trials = 300;
        var raw = await LoadFixtureAsync(token);
        var encoded = Jp2PaletteInput.BuildRedGreenBlue(raw);
        var offset = encoded.AsSpan().IndexOf("pclr"u8);
        var right = encoded.AsSpan().IndexOf("cmap"u8) + sizeof(uint) + Jp2PaletteInput.IndexedRedGreenBlue.Length - 1;
        Jpeg2000HeaderMutations.Check(encoded, Gen.Int[offset - sizeof(uint), right], Trials, token);
    }

    /// <summary>Creates a tile with exactly one empty packet and either an eight- or ten-bit unsigned source.</summary>
    /// <param name="source">The original single-block fixture.</param>
    /// <param name="precision">The bits per reconstructed sample.</param>
    /// <param name="token">Cancels reading fixture headers.</param>
    /// <returns>The structural fixture with no coded coefficients.</returns>
    private static byte[] MakeEmptyTile(ReadOnlySpan<byte> source, int precision, CancellationToken token)
    {
        const int PartLengthOffset = sizeof(ushort) + sizeof(uint);
        var fixture = Jpeg2000SingleBlockFixture.Read(source, token);
        var data = new byte[fixture.PacketStart + 1 + sizeof(ushort)];
        source[..fixture.PacketStart].CopyTo(data);
        source[^sizeof(ushort)..].CopyTo(data.AsSpan(data.Length - sizeof(ushort)));
        data[Jp2PaletteInput.FirstPrecision] = (byte)(precision - 1);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(fixture.FirstTile + PartLengthOffset), fixture.PacketStart + 1 - fixture.FirstTile);
        return data;
    }

    /// <summary>Compiles the mixed-precision table into caller-provided storage.</summary>
    /// <param name="data">The PCLR payload.</param>
    /// <param name="entries">The destination lookup.</param>
    /// <param name="token">Cancels compiling.</param>
    private static void CompileMixedPrecisionPalette(ReadOnlySpan<byte> data, Span<uint> entries, CancellationToken token)
    {
        var boxes = Jp2PaletteBoxes.Create(data, Jp2PaletteInput.IndexedRedGreenBlue);
        Span<Jp2PaletteRoute> routes = stackalloc Jp2PaletteRoute[1];
        var channels = Jp2Channels.Opaque(Jpeg2000Header.ColorComponents) with { Components = 1 };
        _ = Jp2Palette.Compile(boxes, channels, [new(Jpeg2000SamplePrecision.ByteBits, false)], routes, entries, token);
    }

    /// <summary>Builds a table that supplies red, blue and alpha alongside the direct green sample.</summary>
    /// <param name="source">The grayscale codestream to wrap.</param>
    /// <param name="premultiplied">Whether its alpha is associated with stored colours.</param>
    /// <returns>The JP2 container with CDEF assigning channels out of order.</returns>
    private static byte[] MakeMixed(ReadOnlySpan<byte> source, bool premultiplied)
    {
        const byte PremultipliedOpacity = 2;
        var definitions = Jp2PaletteInput.StraightRedGreenBlueAlpha.ToArray();
        definitions[sizeof(ushort) + Jp2OpacityInput.AssociationOffset + 1] = 0x02;
        definitions[sizeof(ushort) + Jp2OpacityInput.DefinitionBytes + Jp2OpacityInput.AssociationOffset + 1] = 1;
        if (premultiplied)
        {
            definitions[^(sizeof(ushort) + 1)] = PremultipliedOpacity;
        }

        return Jp2PaletteInput.Wrap(source, true, [0, 1, 0x03, 0x07, 0x07, 0x07, 0x20, 0x40, 0x80], [0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 1, 0x02], definitions);
    }

    /// <summary>Compares each output pixel with the independently calculated palette colour.</summary>
    /// <param name="indices">The grayscale fixture decoded without a palette.</param>
    /// <param name="redGreenBlueAlpha">The mapped destination.</param>
    /// <param name="mixed">Whether the green sample is used directly.</param>
    /// <returns>Whether all channels match their expected byte.</returns>
    private static bool MatchesBytePalette(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> redGreenBlueAlpha, bool mixed)
    {
        for (var offset = 0; offset < indices.Length; offset += ImageSize.PixelBytes)
        {
            var index = indices[offset];
            if (!redGreenBlueAlpha.Slice(offset, ImageSize.PixelBytes).SequenceEqual([index, mixed ? index : (byte)0, (byte)(byte.MaxValue - index), byte.MaxValue]))
            {
                return false;
            }
        }

        return redGreenBlueAlpha.Length == indices.Length;
    }

    /// <summary>Checks that alpha comes from the complement of reconstructed red.</summary>
    /// <param name="color">The transformed RGB reference.</param>
    /// <param name="redGreenBlueAlpha">The palette output.</param>
    /// <returns>Whether colour and opacity agree for all pixels.</returns>
    private static bool MatchesTransformedOpacity(ReadOnlySpan<byte> color, ReadOnlySpan<byte> redGreenBlueAlpha)
    {
        for (var offset = 0; offset < color.Length; offset += ImageSize.PixelBytes)
        {
            if (!redGreenBlueAlpha.Slice(offset, ImageSize.PixelBytes).SequenceEqual([color[offset], color[offset + 1], color[offset + Blue], (byte)~color[offset]]))
            {
                return false;
            }
        }

        return redGreenBlueAlpha.Length == color.Length;
    }

    /// <summary>Checks a byte-exact packed colour across the entire tile.</summary>
    /// <param name="pixels">The decoded tile bytes.</param>
    /// <param name="packed">The expected little-endian RGBA colour.</param>
    /// <returns>Whether every pixel equals the expected value.</returns>
    private static bool MatchesConstant(ReadOnlySpan<byte> pixels, uint packed)
    {
        const int Bits = Jpeg2000SamplePrecision.ByteBits;
        ReadOnlySpan<byte> expected = [(byte)packed, (byte)(packed >> Bits), (byte)(packed >> (Blue * Bits)), (byte)(packed >> (Alpha * Bits))];
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            if (!pixels.Slice(offset, ImageSize.PixelBytes).SequenceEqual(expected))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Loads the released single-component lossless codestream.</summary>
    /// <param name="token">Cancels loading.</param>
    /// <returns>The encoded bytes.</returns>
    private static Task<byte[]> LoadFixtureAsync(CancellationToken token) => File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", Gray), token);
}
