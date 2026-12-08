// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Exercises T.88 pattern resources and halftone regions through the PDF and red-green-blue-alpha entry points.</summary>
public sealed class Jbig2HalftoneTests
{
    /// <summary>Gets an intentionally rotated, partly clipped pattern grid.</summary>
    private static Jbig2HalftoneInputOptions Rotated
    {
        get
        {
            const int Width = 31;
            const int Height = 15;
            const int PatternWidth = 7;
            const int PatternHeight = 5;
            const int Columns = 9;
            const int Rows = 6;
            const int FirstX = -4 * Jbig2HalftoneInput.Scale;
            const int FirstY = -2 * Jbig2HalftoneInput.Scale;
            const int StepX = 3 * Jbig2HalftoneInput.Scale;
            const int StepY = Jbig2HalftoneInput.Scale + (Jbig2HalftoneInput.Scale / 2);
            const int PatternCount = 5;
            return new(new(Width, Height), new(PatternWidth, PatternHeight), new(new(Columns, Rows), FirstX, FirstY, StepX, StepY), PatternCount, 0, false, 0, false, true, false);
        }
    }

    /// <summary>Checks rotated and clipped arithmetic patterns with the four generic templates.</summary>
    /// <param name="template">The arithmetic template identifier.</param>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The packed bitmap assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task Decode_ArithmeticGrayPlanes_UsesSharedStatisticsAndImplicitTemplates(int template, CancellationToken token)
    {
        var options = Rotated with { Arithmetic = true, Template = template, Skip = true, Globals = true };
        var fixture = Jbig2HalftoneInput.Build(options, token);
        var expected = Jbig2HalftoneInput.Reference(options, token);
        var actual = new byte[expected.Length];
        var size = Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, 1, actual, token);
        await Assert.That(size).IsEqualTo(options.Canvas);
        await Assert.That(MatchesPdf(expected, actual, options.Canvas)).IsTrue();
    }

    /// <summary>Checks a non-byte-aligned collective dictionary and both page output representations.</summary>
    /// <param name="operation">The internal pattern combination operator.</param>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The decoded bitmap assertions.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)1)]
    [Arguments((byte)2)]
    [Arguments((byte)3)]
    [Arguments((byte)4)]
    public async Task Decode_ModifiedModifiedRead_ClipsOverlappingPatternsWithEachOperator(byte operation, CancellationToken token)
    {
        var options = Rotated with { Operation = operation, RegionType = SegmentPayloads.ImmediateHalftone };
        var fixture = Jbig2HalftoneInput.Build(options, token);
        var expected = Jbig2HalftoneInput.Reference(options, token);
        var packed = new byte[expected.Length];
        var redGreenBlueAlpha = new byte[options.Canvas.RedGreenBlueAlphaByteCount];
        _ = Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, [], 1, packed, token);
        _ = Jbig2Images.DecodeEmbedded(fixture.Page, 1, redGreenBlueAlpha, token);
        await Assert.That(MatchesPdf(expected, packed, options.Canvas)).IsTrue();
        await Assert.That(MatchesRedGreenBlueAlpha(expected, redGreenBlueAlpha, options.Canvas)).IsTrue();
    }

    /// <summary>Checks that a required doubly modified read plane marker is read without inspecting its unused bits.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The padding and end marker assertions.</returns>
    [Test]
    public async Task DecodeModifiedModifiedRead_ConcatenatedPlanes_IgnoresPaddingButRequiresMarkers(CancellationToken token)
    {
        // Each block is one white pixel (V(0)), two 12-bit EOFB codes, and seven unused bits.
        byte[] source = [0x80, 0x08, 0x00, 0xFF, 0x80, 0x08, 0x00, 0x81];
        var planes = new byte[source.Length / sizeof(uint)];
        HalftonePlanes.DecodeModifiedModifiedRead(source, new(1, 1), planes, 1, token);
        await Assert.That(planes.AsSpan().SequenceEqual(new byte[planes.Length])).IsTrue();

        source[^1] = 0;
        await Assert.That(() => HalftonePlanes.DecodeModifiedModifiedRead(source, new(1, 1), planes, 1, token)).Throws<InvalidDataException>();
        source[^1] = 0x81;
        await Assert.That(() => HalftonePlanes.DecodeModifiedModifiedRead(source, new(1, 1), planes.AsSpan(0, 1), 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the arithmetic dictionary when its implicit left offset is wider than a signed byte.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The bitmap assertion for the wide patterns.</returns>
    [Test]
    public async Task Decode_ArithmeticDictionary_HandlesTheMaximumPatternWidth(CancellationToken token)
    {
        const int Width = 509;
        const int Height = 7;
        const int PatternCount = 5;
        const int Columns = 5;
        const int PatternHeight = 3;
        const int Step = 127 * Jbig2HalftoneInput.Scale;
        var grid = new Jbig2HalftoneInputGrid(new(Columns, 1), 0, 0, Step, 0);
        var options = new Jbig2HalftoneInputOptions(new(Width, Height), new(byte.MaxValue, PatternHeight), grid, PatternCount, 0, true, 0, false, false, true);
        var fixture = Jbig2HalftoneInput.Build(options, token);
        var expected = Jbig2HalftoneInput.Reference(options, token);
        var actual = new byte[expected.Length];
        _ = Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, 1, actual, token);
        await Assert.That(MatchesPdf(expected, actual, options.Canvas)).IsTrue();
    }

    /// <summary>Checks reuse of global and page-local dictionaries by later regions.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The assertion for the composed bitmap.</returns>
    [Test]
    public async Task Decode_MultipleHalftoneRegions_ReusesGlobalAndLocalDictionaries(CancellationToken token)
    {
        var options = Rotated with { Globals = true };
        var fixture = Jbig2HalftoneInput.Build(options, true, token);
        var expected = Jbig2HalftoneInput.Reference(options, token);
        var actual = new byte[expected.Length];
        _ = Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, 1, actual, token);
        await Assert.That(MatchesPdf(expected, actual, options.Canvas)).IsTrue();
    }

    /// <summary>Checks packed reconstruction when the bitplanes exceed the stack workspace.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The packed pixel assertion.</returns>
    [Test]
    public async Task Decode_WideHalftoneGrid_UsesPooledPlanes(CancellationToken token)
    {
        const int Columns = 95;
        const int Rows = 67;
        var rotated = Rotated;
        var options = rotated with { Grid = rotated.Grid with { Size = new(Columns, Rows) } };
        var fixture = Jbig2HalftoneInput.Build(options, token);
        var expected = Jbig2HalftoneInput.Reference(options, token);
        var actual = new byte[expected.Length];
        _ = Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, 1, actual, token);
        await Assert.That(MatchesPdf(expected, actual, options.Canvas)).IsTrue();
    }

    /// <summary>Rejects malformed pattern dictionaries before or during entropy decoding.</summary>
    /// <param name="payload">The dictionary payload as hexadecimal bytes.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The invalid dictionary assertion.</returns>
    [Test]
    [Arguments("0101")]
    [Arguments("01000100000000")]
    [Arguments("03010100000000")]
    [Arguments("00010100000000")]
    public async Task Decode_InvalidPatternDictionary_RejectsPayload(string payload, CancellationToken token)
    {
        var bytes = Convert.FromHexString(payload);
        await Assert.That(() => PatternDictionaries.Decode(bytes, token).Release()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects malformed or unrepresentable halftone grids without allocating a plane.</summary>
    /// <param name="gridWidth">The replacement grid width, or minus one to truncate the header.</param>
    /// <param name="flags">The replacement halftone coding flags.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The invalid grid assertions.</returns>
    [Test]
    [Arguments(1, (byte)0x79)]
    [Arguments(1, (byte)0x03)]
    [Arguments(1, (byte)0x09)]
    [Arguments(0, (byte)1)]
    [Arguments(int.MaxValue, (byte)1)]
    [Arguments(-1, (byte)1)]
    public async Task Decode_InvalidHalftoneGrid_RejectsPayload(int gridWidth, byte flags, CancellationToken token)
    {
        var options = Rotated with { Globals = true };
        var fixture = Jbig2HalftoneInput.Build(options, token);
        var reader = new Jbig2SegmentReader(fixture.Page, true, token);
        _ = reader.TryRead(out _, token);
        _ = reader.TryRead(out var region, token);
        var grid = region.DataOffset + SegmentPayloads.GenericHeaderLength;
        var payloadLength = fixture.Page.Length;
        if (gridWidth == -1)
        {
            BinaryPrimitives.WriteInt32BigEndian(fixture.Page.AsSpan(region.DataOffset - sizeof(uint)), SegmentPayloads.GenericHeaderLength);
            payloadLength = grid;
        }
        else
        {
            fixture.Page[grid - 1] = flags;
            BinaryPrimitives.WriteInt32BigEndian(fixture.Page.AsSpan(grid), gridWidth);
        }

        var actual = new byte[BilevelBitmap.GetLength(options.Canvas)];
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(fixture.Page.AsSpan(0, payloadLength), fixture.Globals, 1, actual, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a halftone grid whose height is zero or beyond the signed range.</summary>
    /// <param name="gridHeight">The replacement grid height.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The invalid grid assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task Decode_InvalidHalftoneGridHeight_RejectsPayload(int gridHeight, CancellationToken token)
    {
        var options = Rotated with { Globals = true };
        var fixture = Jbig2HalftoneInput.Build(options, token);
        var reader = new Jbig2SegmentReader(fixture.Page, true, token);
        _ = reader.TryRead(out _, token);
        _ = reader.TryRead(out var region, token);
        var grid = region.DataOffset + SegmentPayloads.GenericHeaderLength;
        BinaryPrimitives.WriteInt32BigEndian(fixture.Page.AsSpan(grid + sizeof(uint)), gridHeight);

        var actual = new byte[BilevelBitmap.GetLength(options.Canvas)];
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, 1, actual, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks valid zero-bit grayscale images and malformed segment control fields.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The valid empty-plane and invalid-stream assertions.</returns>
    [Test]
    public async Task Decode_OnePatternAndInvalidReferences_UsesNoPlanesAndChecksBounds(CancellationToken token)
    {
        var constant = Rotated with { Count = 1, Globals = true };
        var fixture = Jbig2HalftoneInput.Build(constant, token);
        var expected = Jbig2HalftoneInput.Reference(constant, token);
        var actual = new byte[expected.Length];
        _ = Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, 1, actual, token);
        await Assert.That(MatchesPdf(expected, actual, constant.Canvas)).IsTrue();
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, [], 1, actual, token)).Throws<InvalidDataException>();

        var invalid = Jbig2HalftoneInput.Build(Rotated with { InvalidValue = true }, token);
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(invalid.Page, invalid.Globals, 1, actual, token)).Throws<InvalidDataException>();
        fixture.Globals[sizeof(uint)] = SegmentPayloads.CodedTable;
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, 1, actual, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that only compatibility mode clamps an out-of-range halftone index.</summary>
    /// <param name="token">Cancels fixture creation and decoding.</param>
    /// <returns>The strict error and complete recovered raster assertions.</returns>
    [Test]
    public async Task Decode_CompatibleHalftone_UsesLastPattern(CancellationToken token)
    {
        var options = Rotated with { Arithmetic = true, InvalidValue = true, Globals = true };
        var fixture = Jbig2HalftoneInput.Build(options, token);
        var expected = Jbig2HalftoneInput.Reference(options, token);
        var actual = new byte[expected.Length];
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, options.Canvas, actual, token)).Throws<InvalidDataException>();
        Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, options.Canvas, actual, Jbig2PdfReadMode.Compatible, token);
        await Assert.That(MatchesPdf(expected, actual, options.Canvas)).IsTrue();
    }

    /// <summary>Checks generated oriented layouts with non-byte-aligned patterns, both entropy codings and all operators.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    [Test]
    public void Decode_GeneratedHalftoneGrids_MatchTheScalarCanvas(CancellationToken token)
    {
        const int Cases = 100;
        const int MaximumWidth = 24;
        const int MaximumHeight = 16;
        const int MaximumCount = 7;
        var dimensions = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        Gen.Select(dimensions, Gen.Int[1, MaximumCount], Gen.Byte[0, PackedRegionRows.Replace], Gen.Bool, Gen.Bool, static (pattern, count, operation, arithmetic, black) =>
                Rotated with { Pattern = pattern, Count = count, Operation = operation, Arithmetic = arithmetic, Skip = arithmetic, Black = black })
            .Sample(options => CheckGenerated(options, token), iter: Cases, threads: 1);
    }

    /// <summary>Compares an original halftone stream with its scalar painter.</summary>
    /// <param name="options">The shape and coding method.</param>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>Whether every packed bit matches.</returns>
    private static bool CheckGenerated(in Jbig2HalftoneInputOptions options, CancellationToken token)
    {
        var fixture = Jbig2HalftoneInput.Build(options, token);
        var expected = Jbig2HalftoneInput.Reference(options, token);
        var actual = new byte[expected.Length];
        _ = Jbig2Images.DecodeEmbeddedBilevel(fixture.Page, fixture.Globals, 1, actual, token);
        return MatchesPdf(expected, actual, options.Canvas);
    }

    /// <summary>Compares native black-one pixels with the PDF's black-zero samples and cleared row padding.</summary>
    /// <param name="expected">The expected native pixels.</param>
    /// <param name="actual">The decoded PDF samples.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <returns>Whether every PDF sample and padding bit matches.</returns>
    private static bool MatchesPdf(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, ImageSize size)
    {
        const int ByteBits = Jbig2HalftoneInput.ByteBits;
        var stride = BilevelBitmap.GetStride(size.Width);
        var mask = byte.MaxValue << ((-size.Width) & (ByteBits - 1));
        for (var index = 0; index < actual.Length; index++)
        {
            var visible = index % stride == stride - 1 ? (byte)mask : byte.MaxValue;
            if (actual[index] != (byte)(~expected[index] & visible))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks the red-green-blue-alpha result against the expected packed black-one page.</summary>
    /// <param name="packed">The expected single-bit samples.</param>
    /// <param name="redGreenBlueAlpha">The decoded red-green-blue-alpha pixels.</param>
    /// <param name="size">The visible image dimensions.</param>
    /// <returns>Whether each pixel has its expected colour and opacity.</returns>
    private static bool MatchesRedGreenBlueAlpha(ReadOnlySpan<byte> packed, ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var shade = BilevelBitmap.Get(packed, stride, x, y) == 0 ? byte.MaxValue : (byte)0;
                var pixel = redGreenBlueAlpha.Slice(((y * size.Width) + x) * ImageSize.PixelBytes, ImageSize.PixelBytes);
                if (!pixel.SequenceEqual([shade, shade, shade, byte.MaxValue]))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
