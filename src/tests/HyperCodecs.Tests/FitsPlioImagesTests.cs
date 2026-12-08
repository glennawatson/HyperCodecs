// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.IO.Compression;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks lossless FITS PLIO_1 pixel-mask tiles.</summary>
public sealed class FitsPlioImagesTests
{
    /// <summary>The offset of the first variable-length descriptor.</summary>
    private const int Descriptor = FitsFraming.BlockBytes + FitsFraming.BlockBytes;

    /// <summary>The offset of the first payload in a one-tile file.</summary>
    private const int Heap = Descriptor + FitsTileColumn.ShortWidth;

    /// <summary>The count of pixels in the independent line-list example.</summary>
    private const int MaskWidth = 27;

    /// <summary>Decodes a line list made by fpack with the current and original IRAF headers.</summary>
    /// <param name="original">Whether to substitute the original three-word header.</param>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadRaw_IndependentLineList(bool original, CancellationToken token)
    {
        var words = original ? "0000000B000B20075006300550031001000250020010" : "00000007FF9C000F00000000000020075006300550031001000250020010";
        var file = WithPayload(Convert.FromHexString(words), MaskWidth, token);
        var destination = new int[MaskWidth];
        var information = FitsImages.ReadRaw(file, destination, token);
        var expected = new int[MaskWidth];
        expected[0x05] = 0x08;
        expected[0x08] = 0x03;
        expected[0x0A] = 0x2001;
        await Assert.That(information.Size).IsEqualTo(new(MaskWidth, 1));
        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Reads the same native label from both fallback column formats.</summary>
    /// <param name="gzip">Whether the fallback tile is gzip-compressed.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ReadRaw_PlioFallbackPreservesNativeInteger(bool gzip, CancellationToken token)
    {
        const int Label = 0x123456;
        var file = WithFallback(gzip, token);
        var labels = new int[1];
        var physical = new double[1];
        _ = FitsImages.ReadRaw(file, labels, token);
        _ = FitsImages.ReadPhysical(file, physical, token);
        await Assert.That(labels[0]).IsEqualTo(Label);
        await Assert.That(physical[0]).IsEqualTo(Label);
    }

    /// <summary>Checks a mask with early and late zeros, level changes with and without output, and absolute levels.</summary>
    /// <param name="token">Cancels encoding and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeTiledSamples_PreservesIntegerMasks(CancellationToken token)
    {
        await Assert.That(RoundTrip<byte>([0, 0x08, 0x08, 0xF0, 0x14, 0x14, 1, 1, 0], token)).IsTrue();
        await Assert.That(RoundTrip<short>([1, 0, 0, 0x70A0, 0x70A0, 0x7080, 0x0080, 0], token)).IsTrue();
        var labels = new[] { 0, 1, FitsPlioFormat.MaximumLevel, 1, 0, 0, 0 };
        await Assert.That(RoundTrip(labels, token)).IsTrue();
        await Assert.That(RoundTrip(Array.ConvertAll(labels, static value => (long)value), token)).IsTrue();
    }

    /// <summary>Checks runs beyond the 12-bit operand, including a distant point after the zero run.</summary>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeTiledSamples_SplitsLongRuns(CancellationToken token)
    {
        const int LongRun = FitsPlioFormat.DataMask + 1;
        var mask = new short[LongRun + LongRun + LongRun + 1];
        mask.AsSpan(0, LongRun).Fill(1);
        mask[LongRun + LongRun + LongRun - 1] = 1;
        await Assert.That(RoundTrip(mask, token)).IsTrue();
    }

    /// <summary>Checks the extended length fields with a line list longer than 32767 encoded words.</summary>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeTiledSamples_PreservesWideExtendedLineList(CancellationToken token)
    {
        var mask = new int[short.MaxValue];
        for (var index = 0; index < mask.Length; index++)
        {
            mask[index] = (index & 1) == 0 ? FitsPlioFormat.MaximumLevel : 1;
        }

        await Assert.That(RoundTrip(mask, token)).IsTrue();
    }

    /// <summary>Rejects compressed words or levels that cannot reconstruct exactly one tile.</summary>
    /// <param name="payload">The line list in big-endian hexadecimal.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("0000")]
    [Arguments("00000000FF9B")]
    [Arguments("00000007FF9C")]
    [Arguments("00000007FF9C80060000000000004001")]
    [Arguments("000000070008FF9C0008000000000000")]
    [Arguments("000000030003")]
    [Arguments("0000007F007F4001")]
    [Arguments("00000006FF9C00080000000000004001")]
    [Arguments("0000000400041000")]
    [Arguments("0000000400048000")]
    [Arguments("0000000400043002")]
    [Arguments("0000000400045000")]
    [Arguments("0000000400044002")]
    [Arguments("0000000400040000")]
    public async Task ReadRaw_RejectsMalformedLineList(string payload, CancellationToken token)
    {
        var file = WithPayload(Convert.FromHexString(payload), 1, token);
        await Assert.That(() => FitsImages.ReadRaw(file, new int[1], token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a mask that cannot be represented without changing its sample values.</summary>
    /// <param name="label">The invalid integer mask label.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(FitsPlioFormat.MaximumLevel + 1)]
    public async Task EncodeTiledSamples_InvalidLabelDoesNotWrite(int label, CancellationToken token)
    {
        const int LabelCount = 2;
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => FitsImages.EncodeTiledSamples([1, label], [LabelCount], FitsScaling.Identity, FitsTileCompression.Plio, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects floating-point images before starting the table.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeTiledSamples_RejectsFloatMask(CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => FitsImages.EncodeTiledSamples([0F], [1], FitsScaling.Identity, FitsTileCompression.Plio, output, token)).Throws<ArgumentException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Fuzzes sparse regions and noisy labels across storage and vector boundaries.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    [Test]
    public void EncodeTiledSamples_FuzzesMaskLabels(CancellationToken token)
    {
        const int MaximumSamples = 129;
        const int Cases = 256;
        var masks = Gen.Int[1, MaximumSamples].SelectMany(static count => Gen.Int[0, FitsPlioFormat.MaximumLevel].Array[count]);
        masks.Sample(values => RoundTrip(values, token), iter: Cases, threads: 1);
        masks.Sample(
            values => RoundTrip(Array.ConvertAll(values, static value => (byte)(value % sizeof(int) == 0 ? 1 : 0)), token),
            iter: Cases,
            threads: 1);
    }

    /// <summary>Checks that an image is recovered without calibrating or truncating its mask labels.</summary>
    /// <typeparam name="T">The exact native FITS sample type.</typeparam>
    /// <param name="mask">The native label array.</param>
    /// <param name="token">Cancels reading and writing.</param>
    /// <returns>Whether the samples are unchanged.</returns>
    private static bool RoundTrip<T>(T[] mask, CancellationToken token)
        where T : unmanaged, IEquatable<T>
    {
        var output = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(mask, [mask.Length], FitsScaling.Identity, FitsTileCompression.Plio, output, token);
        var actual = new T[mask.Length];
        _ = FitsImages.ReadRaw(output.WrittenSpan, actual, token);
        return actual.AsSpan().SequenceEqual(mask);
    }

    /// <summary>Substitutes independent PLIO words into the heap of a one-tile file.</summary>
    /// <param name="payload">The big-endian line-list words.</param>
    /// <param name="count">The logical tile width.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The complete image with a word-counted descriptor.</returns>
    private static byte[] WithPayload(ReadOnlySpan<byte> payload, int count, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(new int[count], [count], FitsScaling.Identity, FitsTileCompression.Plio, writer, token);
        var file = writer.WrittenSpan.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(Descriptor), payload.Length / sizeof(short));
        payload.CopyTo(file.AsSpan(Heap));
        WriteHeaderValue(file, "PCOUNT  = "u8, payload.Length);
        return file;
    }

    /// <summary>Assembles a table with a null primary descriptor and a lossless fallback tile.</summary>
    /// <param name="gzip">Whether to write a gzip or raw descriptor.</param>
    /// <param name="token">Cancels generation.</param>
    /// <returns>The synthetic FITS mask.</returns>
    private static byte[] WithFallback(bool gzip, CancellationToken token)
    {
        const int TwoColumns = 2;
        const int RowBytes = FitsTileColumn.ShortWidth * TwoColumns;
        var file = WithPayload([0, 0], 1, token);
        WriteHeaderValue(file, "NAXIS1  = "u8, RowBytes);
        WriteHeaderValue(file, "TFIELDS = "u8, TwoColumns);
        var cards = file.AsSpan(FitsFraming.BlockBytes, FitsFraming.BlockBytes);
        cards = cards[cards.IndexOf("END     "u8)..];
        cards[..FitsFraming.CardBytes].Fill(FitsFraming.Space);
        var name = gzip ? "TTYPE2  = 'GZIP_COMPRESSED_DATA'"u8 : "TTYPE2  = 'UNCOMPRESSED_DATA'"u8;
        name.CopyTo(cards);
        var format = gzip ? "TFORM2  = '1PB'"u8 : "TFORM2  = '1PJ'"u8;
        format.CopyTo(cards[FitsFraming.CardBytes..]);
        "END"u8.CopyTo(cards[(FitsFraming.CardBytes * TwoColumns)..]);
        var payload = BuildFallbackPayload(gzip);
        WriteHeaderValue(file, "PCOUNT  = "u8, payload.Length);
        var table = file.AsSpan(Descriptor, RowBytes);
        table.Clear();
        BinaryPrimitives.WriteInt32BigEndian(table[FitsTileColumn.ShortWidth..], gzip ? payload.Length : 1);
        payload.CopyTo(file.AsSpan(Descriptor + RowBytes));
        return file;
    }

    /// <summary>Builds the same label in FITS byte order or as a complete gzip member.</summary>
    /// <param name="gzip">Whether to compress the stored label.</param>
    /// <returns>The fallback descriptor payload.</returns>
    private static byte[] BuildFallbackPayload(bool gzip)
    {
        byte[] raw = [0, 0x12, 0x34, 0x56];
        if (!gzip)
        {
            return raw;
        }

        using var payload = new MemoryStream();
        using (var stream = new GZipStream(payload, CompressionLevel.Fastest, leaveOpen: true))
        {
            stream.Write(raw);
        }

        return payload.ToArray();
    }

    /// <summary>Replaces the value field of an existing numeric FITS card.</summary>
    /// <param name="file">The complete FITS file.</param>
    /// <param name="keyword">The keyword including the value marker.</param>
    /// <param name="value">The integer value to write.</param>
    private static void WriteHeaderValue(Span<byte> file, ReadOnlySpan<byte> keyword, int value)
    {
        var offset = file.IndexOf(keyword);
        var field = file.Slice(offset + keyword.Length, FitsFraming.CardBytes - keyword.Length);
        field.Fill(FitsFraming.Space);
        _ = Utf8Formatter.TryFormat(value, field, out _);
    }
}
