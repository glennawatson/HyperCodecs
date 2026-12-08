// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks PDF predictor wire bytes and round trips across packed and vector-width rows.</summary>
public sealed class PdfPredictorRowsTests
{
    /// <summary>The packed depths in ISO 32000-2.</summary>
    private const int TwoBits = 2;

    /// <summary>The width of a half-byte sample.</summary>
    private const int FourBits = 4;

    /// <summary>The number of RGB components per pixel.</summary>
    private const int RedGreenBlue = 3;

    /// <summary>Checks TIFF modular arithmetic, component interleaving and padding.</summary>
    /// <param name="columns">The number of pixels.</param>
    /// <param name="colors">The components per pixel.</param>
    /// <param name="bits">The bits per component.</param>
    /// <param name="samples">The original sample bytes in hex.</param>
    /// <param name="wire">The expected predicted bytes in hex.</param>
    /// <param name="token">Cancels prediction or reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5, 1, 1, "B5", "ED")]
    [Arguments(2, RedGreenBlue, TwoBits, "6CDB", "6F6B")]
    [Arguments(RedGreenBlue, 1, FourBits, "F025", "F125")]
    [Arguments(2, RedGreenBlue, PdfPredictorLayout.ByteBits, "FA10FF001100", "FA10FF060101")]
    [Arguments(2, TwoBits, PdfPredictorLayout.WordBits, "FFFF800600027FFF", "FFFF80060003FFF9")]
    public Task Tiff_KnownSampleBytes_MatchWireFormat(int columns, int colors, int bits, string samples, string wire, CancellationToken token) =>
        AssertWire(new(PdfImagePredictor.TiffHorizontal, columns, colors, bits), samples, wire, token);

    /// <summary>Checks every fixed filter and verifies that decoding treats the tags as authoritative.</summary>
    /// <param name="predictor">The fixed filter used by the encoder.</param>
    /// <param name="wire">The expected predicted bytes in hex.</param>
    /// <param name="token">Cancels prediction or reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PdfImagePredictor.None, "FA0A02FF")]
    [Arguments(PdfImagePredictor.PngNone, "00FA0A0002FF")]
    [Arguments(PdfImagePredictor.PngSub, "01FA100102FD")]
    [Arguments(PdfImagePredictor.PngUp, "02FA0A0208F5")]
    [Arguments(PdfImagePredictor.PngAverage, "03FA8D0385F9")]
    [Arguments(PdfImagePredictor.PngPaeth, "04FA100408FD")]
    public Task Png_FixedFilter_MatchesKnownRows(PdfImagePredictor predictor, string wire, CancellationToken token) =>
        AssertWire(new(predictor, TwoBits, 1, PdfPredictorLayout.ByteBits), "FA0A02FF", wire, token);

    /// <summary>Checks that optimum prediction can change filters by row, including an all-zero row.</summary>
    /// <param name="token">Cancels prediction or reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Png_Optimum_ChoosesIndependentRowFilters(CancellationToken token) =>
        AssertWire(new(PdfImagePredictor.PngOptimum, FourBits, 1, PdfPredictorLayout.ByteBits), "000000003030303030303030", "000000000001300000000200000000", token);

    /// <summary>Round trips generated rows through wide and tail paths without touching the spare destination byte.</summary>
    /// <param name="predictor">The predictor exercised.</param>
    /// <param name="colors">The number of components per pixel.</param>
    /// <param name="bits">The bits per component.</param>
    /// <param name="token">Cancels prediction or reconstruction.</param>
    [Test]
    [Arguments(PdfImagePredictor.TiffHorizontal, RedGreenBlue, 1)]
    [Arguments(PdfImagePredictor.TiffHorizontal, RedGreenBlue, TwoBits)]
    [Arguments(PdfImagePredictor.TiffHorizontal, 1, FourBits)]
    [Arguments(PdfImagePredictor.TiffHorizontal, RedGreenBlue, FourBits)]
    [Arguments(PdfImagePredictor.TiffHorizontal, RedGreenBlue, PdfPredictorLayout.ByteBits)]
    [Arguments(PdfImagePredictor.TiffHorizontal, RedGreenBlue, PdfPredictorLayout.WordBits)]
    [Arguments(PdfImagePredictor.PngOptimum, RedGreenBlue, 1)]
    [Arguments(PdfImagePredictor.PngAverage, RedGreenBlue, PdfPredictorLayout.ByteBits)]
    [Arguments(PdfImagePredictor.PngPaeth, RedGreenBlue, PdfPredictorLayout.ByteBits)]
    [Arguments(PdfImagePredictor.PngPaeth, RedGreenBlue, PdfPredictorLayout.WordBits)]
    public void RoundTrip_GeneratedRows_PreservesOriginalSamples(PdfImagePredictor predictor, int colors, int bits, CancellationToken token)
    {
        const int Columns = 51;
        const int Cases = 160;
        const int ByteBits = PdfPredictorLayout.ByteBits;
        var options = new PdfPredictorOptions(predictor, Columns, colors, bits);
        var samples = (((Columns * colors * bits) + ByteBits - 1) / ByteBits) * RedGreenBlue;
        Gen.Byte.Array[samples].Sample(bytes => RoundTrip(bytes, options, token), iter: Cases, threads: 1);
    }

    /// <summary>Rejects malformed row framing before indexing and invalid tags during reconstruction.</summary>
    /// <param name="token">Cancels prediction or reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InvalidWireBytes_Throws(CancellationToken token)
    {
        var png = new PdfPredictorOptions(PdfImagePredictor.PngOptimum, 1, 1, PdfPredictorLayout.ByteBits);
        var tiff = png with { Predictor = PdfImagePredictor.TiffHorizontal, Columns = TwoBits };
        await Assert.That(() => PdfPredictorRows.Decode([0], png, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfPredictorRows.Decode([0, 1, byte.MaxValue, 0], png, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfPredictorRows.Decode([0], tiff, token)).Throws<InvalidDataException>();
        await Assert.That(() => PdfPredictorRows.DecodeAvailable([byte.MaxValue], png, token)).Throws<InvalidDataException>();
    }

    /// <summary>Uses the preceding row for an incomplete first pixel or drops a tag without samples.</summary>
    /// <param name="wire">The predicted row bytes in hex.</param>
    /// <param name="samples">The expected recovered bytes in hex.</param>
    /// <param name="token">Cancels reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("000A141E0B1825040102", "0A141E0B18250B16")]
    [Arguments("000A141E0B1825030102", "0A141E0B1825060C")]
    [Arguments("000A141E0B182504", "0A141E0B1825")]
    public async Task DecodeAvailable_PartialPngRow_RestoresPresentBytes(string wire, string samples, CancellationToken token)
    {
        var options = new PdfPredictorOptions(PdfImagePredictor.PngOptimum, TwoBits, RedGreenBlue, PdfPredictorLayout.ByteBits);
        var data = Convert.FromHexString(wire);
        var length = PdfPredictorRows.DecodeAvailable(data, options, token);
        await Assert.That(data.AsSpan(0, length).SequenceEqual(Convert.FromHexString(samples))).IsTrue();
    }

    /// <summary>Leaves an incomplete final 16-bit sample's byte untouched.</summary>
    /// <param name="token">Cancels reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAvailable_PartialTiffWord_RestoresOnlyCompleteSamples(CancellationToken token)
    {
        const int Columns = 3;
        var options = new PdfPredictorOptions(PdfImagePredictor.TiffHorizontal, Columns, 1, PdfPredictorLayout.WordBits);
        byte[] predicted = [0xFF, 0xFE, 0x00, 0x03, 0xA5];
        var length = PdfPredictorRows.DecodeAvailable(predicted, options, token);
        await Assert.That(predicted.AsSpan(0, length).SequenceEqual<byte>([0xFF, 0xFE, 0x00, 0x01, 0xA5])).IsTrue();
    }

    /// <summary>Checks that accepting unknown tags is opt-in and supplies the previous row for later Up prediction.</summary>
    /// <param name="token">Cancels reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAvailable_UnknownPngTags_AreOnlyRecoveredWhenRequested(CancellationToken token)
    {
        var options = new PdfPredictorOptions(PdfImagePredictor.PngOptimum, TwoBits, 1, PdfPredictorLayout.ByteBits);
        byte[] tagged = [0x7F, 0x03, 0x04, 0x02, 0x01, 0x02, 0xFF];
        await Assert.That(() => PdfPredictorRows.DecodeAvailable(tagged, options, token)).Throws<InvalidDataException>();
        var length = PdfPredictorRows.DecodeAvailable(tagged, options, PdfPredictorRecovery.TreatUnknownPngFiltersAsNone, token);
        await Assert.That(tagged.AsSpan(0, length).SequenceEqual<byte>([0x03, 0x04, 0x04, 0x06])).IsTrue();
    }

    /// <summary>Checks that a packed padding nibble is reconstructed only when the reader requests it.</summary>
    /// <param name="token">Cancels reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAvailable_TiffPadding_ReconstructsOnlyWhenRequested(CancellationToken token)
    {
        var options = new PdfPredictorOptions(PdfImagePredictor.TiffHorizontal, RedGreenBlue, 1, FourBits);
        byte[] strict = [0x12, 0x34];
        byte[] recovered = [0x12, 0x34];
        _ = PdfPredictorRows.DecodeAvailable(strict, options, token);
        _ = PdfPredictorRows.DecodeAvailable(recovered, options, PdfPredictorRecovery.IncludePackedTiffPadding, token);
        await Assert.That(strict.AsSpan().SequenceEqual<byte>([0x13, 0x64])).IsTrue();
        await Assert.That(recovered.AsSpan().SequenceEqual<byte>([0x13, 0x6A])).IsTrue();
    }

    /// <summary>Checks that a wide row keeps the reconstruction state at byte chunk boundaries.</summary>
    /// <param name="predictor">The row predictor to apply.</param>
    /// <param name="bits">The component width.</param>
    /// <param name="token">Cancels prediction and reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PdfImagePredictor.PngSub, PdfPredictorLayout.ByteBits)]
    [Arguments(PdfImagePredictor.PngUp, PdfPredictorLayout.ByteBits)]
    [Arguments(PdfImagePredictor.PngAverage, PdfPredictorLayout.ByteBits)]
    [Arguments(PdfImagePredictor.PngPaeth, PdfPredictorLayout.ByteBits)]
    [Arguments(PdfImagePredictor.PngPaeth, PdfPredictorLayout.WordBits)]
    [Arguments(PdfImagePredictor.TiffHorizontal, PdfPredictorLayout.ByteBits)]
    [Arguments(PdfImagePredictor.TiffHorizontal, PdfPredictorLayout.WordBits)]
    public async Task DecodeAvailable_WideRows_PreservesStateAcrossChunks(PdfImagePredictor predictor, int bits, CancellationToken token)
    {
        const int Columns = 2051;
        const int Rows = 3;
        const int Seed = 7919;
        var options = new PdfPredictorOptions(predictor, Columns, RedGreenBlue, bits);
        var layout = PdfPredictorLayout.Create(options);
        var samples = new byte[layout.RowBytes * Rows];
        new SeededRandom(Seed).NextBytes(samples);
        var encoded = new byte[PdfPredictorRows.GetEncodedLength(samples.Length, options)];
        var wireLength = PdfPredictorRows.Encode(samples, encoded, options, token);
        var length = PdfPredictorRows.DecodeAvailable(encoded.AsSpan(0, wireLength), options, token);
        await Assert.That(length).IsEqualTo(samples.Length);
        await Assert.That(encoded.AsSpan(0, length).SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Checks Paeth reconstruction across long runs and changes in the preceding RGB row.</summary>
    /// <param name="token">Cancels prediction and reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAvailable_PaethWithFlatRuns_PreservesChannelSums(CancellationToken token)
    {
        const int Columns = 37;
        const int FlatRunBytes = 17;
        const int Rows = 2;
        const int RowBytes = Columns * RedGreenBlue;
        var options = new PdfPredictorOptions(PdfImagePredictor.PngPaeth, Columns, RedGreenBlue, PdfPredictorLayout.ByteBits);
        var original = new byte[RowBytes * Rows];
        for (var index = 0; index < RowBytes; index++)
        {
            original[index] = (byte)((index % RedGreenBlue) + (index / FlatRunBytes));
            original[RowBytes + index] = unchecked((byte)(index * RedGreenBlue));
        }

        var encoded = new byte[PdfPredictorRows.GetEncodedLength(original.Length, options)];
        var written = PdfPredictorRows.Encode(original, encoded, options, token);
        var length = PdfPredictorRows.DecodeAvailable(encoded.AsSpan(0, written - RedGreenBlue), options, token);
        await Assert.That(length).IsEqualTo(original.Length - RedGreenBlue);
        await Assert.That(encoded.AsSpan(0, length).SequenceEqual(original.AsSpan(0, length))).IsTrue();
    }

    /// <summary>Compares recovered prefixes from generated samples at arbitrary wire cut points.</summary>
    /// <param name="predictor">The filter used to generate the wire input.</param>
    /// <param name="depth">The number of bits per component.</param>
    /// <param name="colors">The number of components per pixel.</param>
    /// <param name="token">Cancels prediction and reconstruction.</param>
    [Test]
    [Arguments(PdfImagePredictor.None, 8, 3)]
    [Arguments(PdfImagePredictor.TiffHorizontal, 1, 3)]
    [Arguments(PdfImagePredictor.TiffHorizontal, 2, 3)]
    [Arguments(PdfImagePredictor.TiffHorizontal, 4, 1)]
    [Arguments(PdfImagePredictor.TiffHorizontal, 8, 3)]
    [Arguments(PdfImagePredictor.TiffHorizontal, 16, 3)]
    [Arguments(PdfImagePredictor.PngNone, 1, 1)]
    [Arguments(PdfImagePredictor.PngSub, 8, 3)]
    [Arguments(PdfImagePredictor.PngUp, 8, 3)]
    [Arguments(PdfImagePredictor.PngAverage, 16, 3)]
    [Arguments(PdfImagePredictor.PngPaeth, 8, 3)]
    [Arguments(PdfImagePredictor.PngPaeth, 8, 4)]
    [Arguments(PdfImagePredictor.PngPaeth, 16, 3)]
    [Arguments(PdfImagePredictor.PngOptimum, 8, 3)]
    public void DecodeAvailable_ArbitraryCut_MatchesOriginalPrefix(PdfImagePredictor predictor, int depth, int colors, CancellationToken token)
    {
        const int Columns = 19;
        const int Rows = 3;
        const int Cases = 160;
        var options = new PdfPredictorOptions(predictor, Columns, colors, depth);
        var layout = PdfPredictorLayout.Create(options);
        Gen.Byte.Array[layout.RowBytes * Rows].Sample(bytes => RecoverPrefix(bytes, layout, options, token), iter: Cases, threads: 1);
    }

    /// <summary>Rejects invalid caller options, incomplete samples, overlapping buffers and lengths that overflow.</summary>
    /// <param name="token">Cancels prediction or reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_InvalidArguments_Throws(CancellationToken token)
    {
        var png = new PdfPredictorOptions(PdfImagePredictor.PngOptimum, 1, 1, PdfPredictorLayout.ByteBits);
        byte[] shared = [1, 0];
        await Assert.That(() => PdfPredictorRows.GetEncodedLength(0, png with { Columns = int.MaxValue, Colors = int.MaxValue })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfPredictorRows.GetEncodedLength(int.MaxValue, png)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfPredictorRows.GetEncodedLength(1, png with { Columns = TwoBits })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfPredictorRows.GetEncodedLength(0, png with { BitsPerComponent = RedGreenBlue })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfPredictorRows.GetEncodedLength(0, png with { Predictor = PdfImagePredictor.Unspecified })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfPredictorRows.Encode([1], [0], png, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PdfPredictorRows.Encode(shared.AsSpan(0, 1), shared, png, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Observes cancellation even when no rows need reconstruction or prediction.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyInput_CancelledToken_Throws()
    {
        var options = new PdfPredictorOptions(PdfImagePredictor.None, 1, 1, 1);
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => PdfPredictorRows.Decode([], options, token)).Throws<OperationCanceledException>();
        await Assert.That(() => PdfPredictorRows.DecodeAvailable([], options, token)).Throws<OperationCanceledException>();
        await Assert.That(() => PdfPredictorRows.Encode([], [], options, token)).Throws<OperationCanceledException>();
    }

    /// <summary>Compares encoding and decoding separately against hand-calculated rows.</summary>
    /// <param name="options">The predictor options.</param>
    /// <param name="samples">The expected original bytes in hex.</param>
    /// <param name="encoding">The expected predicted bytes in hex.</param>
    /// <param name="token">Cancels prediction or reconstruction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task AssertWire(PdfPredictorOptions options, string samples, string encoding, CancellationToken token)
    {
        var original = Convert.FromHexString(samples);
        var encoded = Convert.FromHexString(encoding);
        var destination = new byte[PdfPredictorRows.GetEncodedLength(original.Length, options)];
        await Assert.That(PdfPredictorRows.Encode(original, destination, options, token)).IsEqualTo(encoded.Length);
        await Assert.That(destination.AsSpan().SequenceEqual(encoded)).IsTrue();
        var decoding = options.Predictor >= PdfImagePredictor.PngNone ? options with { Predictor = PdfImagePredictor.PngNone } : options;
        var restored = PdfPredictorRows.Decode(encoded, decoding, token);
        await Assert.That(restored).IsEqualTo(original.Length);
        await Assert.That(encoded.AsSpan(0, restored).SequenceEqual(original)).IsTrue();
    }

    /// <summary>Checks one generated image using caller-owned buffers.</summary>
    /// <param name="samples">The original sample bytes.</param>
    /// <param name="options">The layout and predictor to test.</param>
    /// <param name="token">Cancels prediction or reconstruction.</param>
    /// <returns>Whether prediction preserves every byte of the original.</returns>
    private static bool RoundTrip(byte[] samples, PdfPredictorOptions options, CancellationToken token)
    {
        var destination = new byte[PdfPredictorRows.GetEncodedLength(samples.Length, options) + 1];
        destination[^1] = byte.MaxValue;
        var written = PdfPredictorRows.Encode(samples, destination, options, token);
        var restored = PdfPredictorRows.Decode(destination.AsSpan(0, written), options, token);
        return restored == samples.Length && destination[^1] == byte.MaxValue && destination.AsSpan(0, restored).SequenceEqual(samples);
    }

    /// <summary>Checks a generated stream at a cut determined by its first source byte.</summary>
    /// <param name="samples">The expected unfiltered rows.</param>
    /// <param name="layout">The byte lengths of the original and predicted rows.</param>
    /// <param name="options">The predictor and sample layout.</param>
    /// <param name="token">Cancels prediction and reconstruction.</param>
    /// <returns>Whether the recovered bytes match the original prefix.</returns>
    private static bool RecoverPrefix(byte[] samples, PdfPredictorLayout layout, PdfPredictorOptions options, CancellationToken token)
    {
        var encoded = new byte[PdfPredictorRows.GetEncodedLength(samples.Length, options)];
        var wireLength = PdfPredictorRows.Encode(samples, encoded, options, token);
        var cut = (int)((long)samples[0] * wireLength / byte.MaxValue);
        var completeRows = Math.DivRem(cut, layout.EncodedRowBytes, out var remainder);
        var expectedLength = (completeRows * layout.RowBytes) + Math.Max(0, remainder - (layout.EncodedRowBytes - layout.RowBytes));
        var completeWord = options.Predictor != PdfImagePredictor.TiffHorizontal || options.BitsPerComponent != PdfPredictorLayout.WordBits || cut % sizeof(ushort) == 0;
        var comparableLength = completeWord ? expectedLength : expectedLength - 1;
        var boundaryByte = cut == 0 ? (byte)0 : encoded[cut - 1];
        var recovered = PdfPredictorRows.DecodeAvailable(encoded.AsSpan(0, cut), options, token);
        return recovered == expectedLength && encoded.AsSpan(0, comparableLength).SequenceEqual(samples.AsSpan(0, comparableLength)) && (completeWord || encoded[cut - 1] == boundaryByte);
    }
}
