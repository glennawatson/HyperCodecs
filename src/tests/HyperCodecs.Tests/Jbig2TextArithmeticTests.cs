// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks arithmetic text strips, with direct control over the coded integers and symbol identifiers.</summary>
public sealed class Jbig2TextArithmeticTests
{
    /// <summary>The staging buffer size of the arithmetic encoder.</summary>
    private const int StagingBytes = 512;

    /// <summary>The side of the output bitmap.</summary>
    private const int Side = 4;

    /// <summary>The width and height of each test symbol.</summary>
    private const int SymbolSide = 2;

    /// <summary>The number of available symbols.</summary>
    private const int Symbols = 3;

    /// <summary>The size of the identifier space, which has one more value than there are symbols.</summary>
    private const int IdentifierSpace = 4;

    /// <summary>A symbol identifier past the available symbols.</summary>
    private const int UnavailableIdentifier = 3;

    /// <summary>The script value that selects an out-of-band code.</summary>
    private const int OutOfBand = int.MaxValue;

    /// <summary>A within-strip offset past the strip.</summary>
    private const int OffsetBeyondStrip = 5;

    /// <summary>A non-binary refinement flag.</summary>
    private const int BadFlag = 2;

    /// <summary>The packed row of two overlapping two-pixel symbols.</summary>
    private const byte TwoOverlappingSymbols = 0xE0;

    /// <summary>The pixels of each test symbol row.</summary>
    private const byte SymbolRow = 0xC0;

    /// <summary>The script kind that selects a symbol identifier.</summary>
    private const IntegerContext IdentifierKind = (IntegerContext)(-1);

    /// <summary>The script that opens the first strip at the origin.</summary>
    private static readonly (IntegerContext Kind, int Value)[] Opening =
        [(IntegerContext.Strip, 0), (IntegerContext.Strip, 0), (IntegerContext.First, 0)];

    /// <summary>The packed output rows of the overlapping instances.</summary>
    private static readonly byte[] OverlappingRows = [TwoOverlappingSymbols, TwoOverlappingSymbols, 0, 0];

    /// <summary>The packed output rows of a symbol placed one row down.</summary>
    private static readonly byte[] LowerRows = [0, SymbolRow, SymbolRow, 0];

    /// <summary>Gets the compact refinement settings.</summary>
    private static RefinementSettings Compact => new(true, false, 0, 0, 0, 0);

    /// <summary>Draws two overlapping symbols into a white output.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the output is compared.</returns>
    [Test]
    public async Task Decode_TwoInstances_DrawsOverlappingSymbols(CancellationToken cancellationToken)
    {
        var settings = Settings(instances: 2, stripSize: 1, black: false, refinement: null);
        var output = Decode(settings, [.. Opening, (IdentifierKind, 0), (IntegerContext.Next, 0), (IdentifierKind, 1), (IntegerContext.Next, OutOfBand)], cancellationToken);
        await Assert.That(output).IsEquivalentTo(OverlappingRows);
    }

    /// <summary>Draws an unrefined instance, and fills a black region with its default shade.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the output is compared.</returns>
    [Test]
    public async Task Decode_BlackRegionWithRefinementFlagOff_StaysBlack(CancellationToken cancellationToken)
    {
        var settings = Settings(instances: 1, stripSize: 1, black: true, refinement: Compact);
        var output = Decode(settings, [.. Opening, (IdentifierKind, 0), (IntegerContext.Refined, 0), (IntegerContext.Next, OutOfBand)], cancellationToken);
        await Assert.That(output).IsEquivalentTo(Enumerable.Repeat(byte.MaxValue, Side).ToArray());
    }

    /// <summary>Rejects an identifier that selects no symbol.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_IdentifierPastSymbols_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var settings = Settings(instances: 1, stripSize: 1, black: false, refinement: null);
        await Assert.That(() => Decode(settings, [.. Opening, (IdentifierKind, UnavailableIdentifier)], cancellationToken))
            .Throws<InvalidDataException>().WithMessageContaining("unavailable symbol");
    }

    /// <summary>Rejects a strip that continues after the declared instances.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_StripPastInstanceCount_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var settings = Settings(instances: 1, stripSize: 1, black: false, refinement: null);
        await Assert.That(() => Decode(settings, [.. Opening, (IdentifierKind, 0), (IntegerContext.Next, 0)], cancellationToken))
            .Throws<InvalidDataException>().WithMessageContaining("exceeds the declared");
    }

    /// <summary>Rejects a symbol offset that lies outside its strip.</summary>
    /// <param name="offset">The offset within the strip.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(OffsetBeyondStrip)]
    [Arguments(-OffsetBeyondStrip)]
    public async Task Decode_OffsetOutsideStrip_ThrowsInvalidData(int offset, CancellationToken cancellationToken)
    {
        var settings = Settings(instances: 1, stripSize: SymbolSide, black: false, refinement: null);
        await Assert.That(() => Decode(settings, [.. Opening, (IntegerContext.WithinStrip, offset)], cancellationToken))
            .Throws<InvalidDataException>().WithMessageContaining("outside its text strip");
    }

    /// <summary>Places a symbol at an offset inside a taller strip.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the output is compared.</returns>
    [Test]
    public async Task Decode_OffsetInsideStrip_DrawsLower(CancellationToken cancellationToken)
    {
        var settings = Settings(instances: 1, stripSize: SymbolSide, black: false, refinement: null);
        var output = Decode(settings, [.. Opening, (IntegerContext.WithinStrip, 1), (IdentifierKind, 0), (IntegerContext.Next, OutOfBand)], cancellationToken);
        await Assert.That(output).IsEquivalentTo(LowerRows);
    }

    /// <summary>Rejects coordinates outside the signed range on either side.</summary>
    /// <param name="value">The coordinate.</param>
    /// <returns>A task that completes after the coordinate is rejected.</returns>
    [Test]
    [Arguments((long)int.MaxValue + 1)]
    [Arguments((long)int.MinValue - 1)]
    public async Task ValidateCoordinate_OutsideSignedRange_ThrowsInvalidData(long value) =>
        await Assert.That(() => TextArithmetic.ValidateCoordinate(value)).Throws<InvalidDataException>();

    /// <summary>Rejects a refinement flag that is not zero or one.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_NonBinaryRefinementFlag_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var settings = Settings(instances: 1, stripSize: 1, black: false, refinement: Compact);
        await Assert.That(() => Decode(settings, [.. Opening, (IdentifierKind, 0), (IntegerContext.Refined, BadFlag)], cancellationToken))
            .Throws<InvalidDataException>().WithMessageContaining("not binary");
    }

    /// <summary>Rejects a strip origin that leaves the signed range.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_StripOriginBeyondRange_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var settings = Settings(instances: 1, stripSize: 1, black: false, refinement: null);
        await Assert.That(() => Decode(settings, [(IntegerContext.Strip, int.MinValue)], cancellationToken))
            .Throws<InvalidDataException>().WithMessageContaining("signed range");
    }

    /// <summary>Places a symbol from each reference corner and orientation.</summary>
    /// <param name="transposed">Whether the strip runs down the page.</param>
    /// <param name="right">Whether the reference corner is on the right.</param>
    /// <param name="bottom">Whether the reference corner is at the bottom.</param>
    /// <param name="firstRow">The expected first inked row.</param>
    /// <param name="mask">The expected mask of both inked rows.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>A task that completes after the assertions.</returns>
    [Test]
    [Arguments(false, false, false, 2, (byte)0x60)]
    [Arguments(false, false, true, 1, (byte)0x60)]
    [Arguments(true, false, false, 1, (byte)0x30)]
    [Arguments(true, true, false, 1, (byte)0x60)]
    public async Task DrawInstance_ReferenceCorner_PlacesSymbol(bool transposed, bool right, bool bottom, int firstRow, byte mask, CancellationToken cancellationToken)
    {
        var symbol = SymbolBitmap.Rent(new(SymbolSide, SymbolSide));
        try
        {
            symbol.Pixels.Clear();
            symbol.Pixels[0] = 0xC0;
            symbol.Pixels[1] = 0xC0;
            var settings = Settings(instances: 1, stripSize: 1, black: false, refinement: null) with { Right = right, Bottom = bottom, Transposed = transposed };
            var output = new byte[Side];
            var advance = TextArithmetic.DrawInstance(symbol, settings, new(1, SymbolSide), output, cancellationToken);
            var expected = new byte[Side];
            expected[firstRow] = mask;
            expected[firstRow + 1] = mask;

            await Assert.That(output).IsEquivalentTo(expected);
            await Assert.That(advance).IsEqualTo(SymbolSide - 1);
        }
        finally
        {
            symbol.Release();
        }
    }

    /// <summary>Builds text settings for the test bitmap.</summary>
    /// <param name="instances">The declared instance count.</param>
    /// <param name="stripSize">The strip size.</param>
    /// <param name="black">Whether the region starts black.</param>
    /// <param name="refinement">The refinement settings, or null.</param>
    /// <returns>The settings.</returns>
    private static TextSettings Settings(int instances, int stripSize, bool black, RefinementSettings? refinement) =>
        new(new(Side, Side), instances, stripSize, Right: false, Bottom: false, Transposed: false, Operation: 0, black, DeltaAlong: 0, refinement);

    /// <summary>Encodes a script of integers and identifiers, then decodes it as a text region.</summary>
    /// <param name="settings">The text settings.</param>
    /// <param name="script">The integer kinds and values, where the identifier kind selects a symbol identifier.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed output bitmap.</returns>
    private static byte[] Decode(in TextSettings settings, (IntegerContext Kind, int Value)[] script, CancellationToken cancellationToken)
    {
        var payload = new FaxPayloadStorage(StagingBytes);
        var symbols = new SymbolBitmap[Symbols];
        for (var index = 0; index < symbols.Length; index++)
        {
            symbols[index] = SymbolBitmap.Rent(new(SymbolSide, SymbolSide));
            symbols[index].Pixels.Fill(SymbolRow);
        }

        try
        {
            Span<byte> staging = stackalloc byte[StagingBytes];
            Span<byte> inlineEncode = stackalloc byte[ArithmeticSymbolIdentifiers.InlineCount];
            using var encodeIdentifiers = new ArithmeticSymbolIdentifiers(IdentifierSpace, inlineEncode);
            var encodeStates = new byte[ArithmeticIntegers.StateCount];
            var encoder = new ArithmeticEncoder(ref payload, staging);
            foreach (var (kind, value) in script)
            {
                if (kind == IdentifierKind)
                {
                    ArithmeticSymbolIdentifiers.Write(ref encoder, encodeIdentifiers, value);
                }
                else
                {
                    ArithmeticIntegers.Write(ref encoder, encodeStates, kind, value == OutOfBand ? null : value);
                }
            }

            encoder.Finish();
            Span<byte> inlineDecode = stackalloc byte[ArithmeticSymbolIdentifiers.InlineCount];
            using var decodeIdentifiers = new ArithmeticSymbolIdentifiers(IdentifierSpace, inlineDecode);
            var states = new TextStates(symbols, decodeIdentifiers, new byte[ArithmeticIntegers.StateCount], new byte[RefinementBitmaps.ContextCount]);
            var decoder = new ArithmeticDecoder(payload.WrittenSpan);
            var output = new byte[Side];
            TextArithmetic.Decode(ref decoder, settings, states, output, cancellationToken);
            return output;
        }
        finally
        {
            payload.Release();
            foreach (var symbol in symbols)
            {
                symbol.Release();
            }
        }
    }
}
