// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks codestream-level Annex K reconstruction before JPX presentation.</summary>
public sealed class Jpeg2000NonlinearityTests
{
    /// <summary>Checks the square-root gamma, including the endpoints, through the packed reader.</summary>
    /// <param name="token">Cancels the round trip.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_Gamma_AppliesBeforePackedConversion(CancellationToken token)
    {
        const int Width = 4;
        var size = new ImageSize(Width, 1);
        var raw = Jpeg2000NonlinearInput.EncodeGray([0x00, 0x40, 0x80, 0xFF], size, Jpeg2000EncodingOptions.Default, token);
        var source = Jpeg2000NonlinearInput.WithMain(raw, Jpeg2000NonlinearInput.SquareRoot);
        var image = ImageDecoders.Load(source, token);
        await Assert.That(image.Size).IsEqualTo(size);
        await Assert.That(image.Pixels.Span.SequenceEqual<byte>([
            0x00, 0x00, 0x00, 0xFF, 0x80, 0x80, 0x80, 0xFF, 0xB5, 0xB5, 0xB5, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF])).IsTrue();
    }

    /// <summary>Checks the signed output range and exact interpolated codes of a descending LUT.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_LookupTable_ReportsTransformedPrecision(CancellationToken token)
    {
        const int Width = 4;
        const int InvertedQuarter = 16_319;
        const int InvertedMidpoint = -129;
        var raw = Jpeg2000NonlinearInput.EncodeGray([0x00, 0x40, 0x80, 0xFF], new(Width, 1), Jpeg2000EncodingOptions.Default, token);
        var source = Jpeg2000NonlinearInput.WithMain(raw, Jpeg2000NonlinearInput.Invert);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var information = Jpeg2000Decoder.GetPlanarInformation(source, planes, token);
        Span<int> samples = stackalloc int[Width];
        var reconstructed = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        var precision = planes[0].Precision;
        var matches = samples.SequenceEqual([short.MaxValue, InvertedQuarter, InvertedMidpoint, short.MinValue]);
        await Assert.That(information).IsEqualTo(reconstructed);
        await Assert.That(precision).IsEqualTo(new(Jpeg2000SamplePrecision.WordBits, true));
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Reads a signed two-byte chroma key for a component coded with one byte per sample.</summary>
    /// <param name="token">Cancels fixture creation and rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_LookupTableWithChromaKey_MatchesPostTransformCodes(CancellationToken token)
    {
        const int Width = 2;
        const long Transparent = -129;
        var raw = Jpeg2000NonlinearInput.EncodeGray([0x40, 0x80], new(Width, 1), Jpeg2000EncodingOptions.Default, token);
        var codestream = Jpeg2000NonlinearInput.WithMain(raw, Jpeg2000NonlinearInput.Invert);
        var header = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(header, "colr"u8, [0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x11]);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "opct"u8, [0x02, 0x01, 0xFF, 0x7F]);
        var source = JpxMetadataInput.Wrap(codestream, header.WrittenSpan, [], layer.WrittenSpan);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<long> key = stackalloc long[1];
        metadata.CopyChromaKey(key, token);
        var matches = metadata.GetChannelPrecision(0) == new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.WordBits, true) && key[0] == Transparent;
        var image = ImageDecoders.Load(source, token);
        await Assert.That(matches).IsTrue();
        await Assert.That(image.Pixels.Span.SequenceEqual<byte>([0xBF, 0xBF, 0xBF, 0xFF, 0x7F, 0x7F, 0x7F, 0x00])).IsTrue();
    }

    /// <summary>Checks that the widest nonlinear output is not narrowed to the original eight bits.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_LookupTable_UsesThirtyEightBitEndpoints(CancellationToken token)
    {
        const int Width = 2;
        const int Precision = Jpeg2000SamplePrecision.MaximumDeclaredBits;
        const long Maximum = (1L << Precision) - 1;
        var raw = Jpeg2000NonlinearInput.EncodeGray([0, byte.MaxValue], new(Width, 1), Jpeg2000EncodingOptions.Default, token);
        var source = Jpeg2000NonlinearInput.WithMain(raw, Jpeg2000NonlinearInput.Wide);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        _ = Jpeg2000Decoder.GetWidePlanarInformation(source, planes, token);
        Span<long> samples = stackalloc long[Width];
        _ = Jpeg2000Decoder.DecodeWidePlanar(source, samples, token);
        var packed = ImageDecoders.Load(source, token);
        var precision = planes[0].Precision;
        var matches = samples.SequenceEqual([0L, Maximum]);
        await Assert.That(precision).IsEqualTo(new(Precision, false));
        await Assert.That(matches).IsTrue();
        await Assert.That(packed.Pixels.Span.SequenceEqual<byte>([0, 0, 0, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue])).IsTrue();
    }

    /// <summary>Checks the bijection of the negative end codes and the identity on nonnegative samples.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_SignMagnitude_ReversesOnlyNegativeCodes(CancellationToken token)
    {
        const int Width = 4;
        var size = new ImageSize(Width, 1);
        var raw = new ArrayBufferWriter<byte>();
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true));
        Jpeg2000Encoder.EncodePlanarCodestream([sbyte.MinValue, -1, 0, sbyte.MaxValue], size, [plane], Jpeg2000EncodingOptions.Default, raw, token);
        var source = Jpeg2000NonlinearInput.WithMain(raw.WrittenSpan, [0xFF, 0xFF, 0x87, 0x03]);
        Span<int> samples = stackalloc int[Width];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.SequenceEqual([-1, sbyte.MinValue, 0, sbyte.MaxValue])).IsTrue();
    }

    /// <summary>Checks both sides of the gamma toe and clipping at the signed limits.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_SignedGamma_PreservesTheToeAndClipsTheCurve(CancellationToken token)
    {
        const int Width = 4;
        const int NegativeCurve = -64;
        const int NegativeToe = -16;
        const int PositiveToe = 16;
        const int PositiveCurve = 64;
        const int ToeMagnitude = 8;
        var size = new ImageSize(Width, 1);
        var raw = new ArrayBufferWriter<byte>();
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true));
        Jpeg2000Encoder.EncodePlanarCodestream([NegativeCurve, NegativeToe, PositiveToe, PositiveCurve], size, [plane], Jpeg2000EncodingOptions.Default, raw, token);
        ReadOnlySpan<byte> gamma = [0xFF, 0xFF, 0x87, 0x01, 0x02, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x40, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00];
        var source = Jpeg2000NonlinearInput.WithMain(raw.WrittenSpan, gamma);
        Span<int> samples = stackalloc int[Width];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.SequenceEqual([sbyte.MinValue, -ToeMagnitude, ToeMagnitude, sbyte.MaxValue])).IsTrue();
    }

    /// <summary>Checks clipping outside a bounded domain and interpolation across multiple intervals.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_BoundedLookupTable_ClipsAndInterpolates(CancellationToken token)
    {
        const int Width = 5;
        var raw = Jpeg2000NonlinearInput.EncodeGray([0x00, 0x55, 0x80, 0xAA, 0xFF], new(Width, 1), Jpeg2000EncodingOptions.Default, token);
        ReadOnlySpan<byte> table = [0xFF, 0xFF, 0x07, 0x02, 0x00, 0x02, 0x55, 0x55, 0x55, 0x55, 0xAA, 0xAA, 0xAA, 0xAA, 0x08, 0x00, 0x80, 0xFF];
        var source = Jpeg2000NonlinearInput.WithMain(raw, table);
        Span<int> samples = stackalloc int[Width];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.SequenceEqual([0, 0, 0x81, 0xFF, 0xFF])).IsTrue();
    }

    /// <summary>Verifies every byte code when a large tile can share a precomputed transform table.</summary>
    /// <param name="lookup">Whether to use the descending table instead of the square-root curve.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanar_LargeByteTile_MatchesEachDirectCode(bool lookup, CancellationToken token)
    {
        const int Width = byte.MaxValue + 1;
        const int Height = 2;
        const int WordStepsPerByte = ushort.MaxValue / byte.MaxValue;
        var size = new ImageSize(Width, Height);
        var source = new byte[Width * Height];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = (byte)(index % Width);
        }

        var settings = Jpeg2000EncodingOptions.Default with { TileSize = size };
        var raw = Jpeg2000NonlinearInput.EncodeGray(source, size, settings, token);
        var encoded = Jpeg2000NonlinearInput.WithMain(raw, lookup ? Jpeg2000NonlinearInput.Invert : Jpeg2000NonlinearInput.SquareRoot);
        var decoded = new int[source.Length];
        _ = Jpeg2000Decoder.DecodePlanar(encoded, decoded, token);
        var matches = true;
        for (var index = 0; index < decoded.Length; index++)
        {
            var code = source[index];
            var expected = lookup ? short.MaxValue - (code * WordStepsPerByte) : (int)Math.Round(Math.Sqrt(code * byte.MaxValue));
            matches &= decoded[index] == expected;
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks that a tile can disable the main transform without affecting its neighbour.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_TileDefault_OverridesMainComponent(CancellationToken token)
    {
        const int Width = 4;
        const int TileWidth = 2;
        var settings = Jpeg2000EncodingOptions.Default with { TileSize = new(TileWidth, 1) };
        var raw = Jpeg2000NonlinearInput.EncodeGray([0x40, 0x40, 0x40, 0x40], new(Width, 1), settings, token);
        ReadOnlySpan<byte> gamma = [0x00, 0x00, .. Jpeg2000NonlinearInput.SquareRoot[sizeof(ushort)..]];
        var main = Jpeg2000NonlinearInput.WithMain(raw, gamma);
        var source = Jpeg2000NonlinearInput.WithTile(main, [0xFF, 0xFF, 0x07, 0x00], 1);
        Span<int> samples = stackalloc int[Width];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.SequenceEqual([0x80, 0x80, 0x40, 0x40])).IsTrue();
    }

    /// <summary>Checks that row and tile callbacks deliver the same codes and precision as full-plane decoding.</summary>
    /// <param name="empty">Whether the reversible packet contains no coded data.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeRowsAndTiles_LookupTable_DeliversNativeSignedCodes(bool empty, CancellationToken token)
    {
        const int Width = 2;
        const byte Midpoint = 0x80;
        var size = new ImageSize(Width, Width);
        var pixel = empty ? Midpoint : (byte)0;
        var raw = Jpeg2000NonlinearInput.EncodeGray([pixel, pixel, pixel, pixel], size, Jpeg2000EncodingOptions.Default, token);
        var source = Jpeg2000NonlinearInput.WithMain(raw, Jpeg2000NonlinearInput.Invert);
        var expected = new int[Width * Width];
        _ = Jpeg2000Decoder.DecodePlanar(source, expected, token);
        var tiles = new int[expected.Length];
        var rows = new int[expected.Length];
        _ = Jpeg2000Decoder.DecodePlanarTiles(source, 0, CopyTile, ref tiles, token);
        _ = Jpeg2000Decoder.DecodePlanarRows(source, 0, CopyRow, ref rows, token);
        await Assert.That(tiles.AsSpan().SequenceEqual(expected) && rows.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects repeated definitions in one component scope.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_RepeatedTransform_RejectsMarker(CancellationToken token)
    {
        var raw = Jpeg2000NonlinearInput.EncodeGray([0], new(1, 1), Jpeg2000EncodingOptions.Default, token);
        var main = Jpeg2000NonlinearInput.WithMain(raw, Jpeg2000NonlinearInput.Invert);
        var source = Jpeg2000NonlinearInput.WithMain(main, Jpeg2000NonlinearInput.SquareRoot);
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(source, new int[1], token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the row precision before storing its samples.</summary>
    /// <param name="row">The reconstructed row.</param>
    /// <param name="destination">The test sample buffer.</param>
    /// <param name="token">Cancels copying the row.</param>
    private static void CopyRow(scoped Jpeg2000PlanarRow row, scoped ref int[] destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CheckSignedWord(row.Plane.Precision);
        row.Samples.CopyTo(destination.AsSpan((int)row.Row * row.Plane.Size.Width));
    }

    /// <summary>Checks the tile precision before storing its samples.</summary>
    /// <param name="tile">The reconstructed tile.</param>
    /// <param name="destination">The test sample buffer.</param>
    /// <param name="token">Cancels copying the tile.</param>
    private static void CopyTile(scoped Jpeg2000PlanarTile tile, scoped ref int[] destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CheckSignedWord(tile.Planes[0].Precision);
        tile.Samples.CopyTo(destination);
    }

    /// <summary>Requires the signed 16-bit precision specified in the fixture's marker.</summary>
    /// <param name="precision">The reconstructed bit depth and signedness.</param>
    /// <exception cref="InvalidDataException">The callback reports the wrong precision.</exception>
    private static void CheckSignedWord(Jpeg2000SamplePrecision precision)
    {
        if (precision != new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.WordBits, true))
        {
            throw new InvalidDataException("The reconstructed samples must use the marker's signed precision.");
        }
    }
}
