// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG quality estimation without reading entropy-coded data.</summary>
public sealed class JpegQualityTests
{
    /// <summary>The number of entries in a quantisation table.</summary>
    private const int Steps = 64;

    /// <summary>The selector prefix for a 16-bit DQT entry.</summary>
    private const byte WideSelector = 0x10;

    /// <summary>The standard example quality before scaling.</summary>
    private const int BaseQuality = 50;

    /// <summary>The top of the conventional quality scale.</summary>
    private const int HighestQuality = 100;

    /// <summary>Verifies every configured quality, including low-quality tables with eight-bit clamping.</summary>
    /// <param name="cancellationToken">Cancels verification and encoding.</param>
    /// <returns>A task that completes after checking all 100 settings.</returns>
    [Test]
    public async Task TryEstimate_AnnexKEncoder_RecoversEveryQuality(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        for (var quality = 1; quality <= HighestQuality; quality++)
        {
            writer.ResetWrittenCount();
            JpegEncoder.EncodeGray([0x36], new(1, 1), quality, writer, cancellationToken);
            await Assert.That(JpegQuality.TryEstimate(writer.WrittenSpan, out var actual, cancellationToken)).IsTrue();
            await Assert.That(actual).IsEqualTo(quality);
        }
    }

    /// <summary>Checks wide quantisers, including the seam with eight-bit reference totals.</summary>
    /// <param name="quality">The conventional quality used to scale the Annex K table.</param>
    /// <param name="cancellationToken">Cancels encoding and marker parsing.</param>
    /// <returns>A task that completes after checking the synthetic header.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(16)]
    [Arguments(23)]
    [Arguments(24)]
    [Arguments(50)]
    [Arguments(100)]
    public async Task TryEstimate_WideTables_UsesUnclampedReference(int quality, CancellationToken cancellationToken)
    {
        const int Percent = 100;
        const int LowNumerator = BaseQuality * Percent;
        var reference = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray([0x36], new(1, 1), BaseQuality, reference, cancellationToken);
        var source = JpegQualityScan.ReadPrimaryTable(reference.WrittenSpan, cancellationToken);
        var scale = quality < BaseQuality ? LowNumerator / quality : (Percent - quality) * sizeof(ushort);
        var table = new byte[1 + (Steps * sizeof(ushort))];
        table[0] = WideSelector;
        for (var index = 0; index < Steps; index++)
        {
            var value = Math.Max(1, ((source[index] * scale) + BaseQuality) / Percent);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(1 + (index * sizeof(ushort))), (ushort)value);
        }

        var jpeg = Header(table, precision: 0x0C, selector: 0);
        await Assert.That(JpegQuality.TryEstimate(jpeg.WrittenSpan, out var actual, cancellationToken)).IsTrue();
        await Assert.That(actual).IsEqualTo(quality);
    }

    /// <summary>Checks marker fill, nested marker bytes, table order, and replacement before the scan.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after validating the chosen table.</returns>
    [Test]
    public async Task TryEstimate_ReorderedAndRedefinedTables_UsesLatestSelectedTable(CancellationToken cancellationToken)
    {
        const byte Selected = 2;
        var output = new ArrayBufferWriter<byte>();
        output.Write<byte>([0xFF, 0xD8, 0xFF]);
        WriteSegment(output, JpegMarker.Application0, [0xFF, 0xDB, 0, 0]);
        var tables = new byte[(1 + Steps) * sizeof(ushort)];
        tables.AsSpan().Fill(byte.MaxValue);
        tables[0] = 0;
        tables[1 + Steps] = Selected;
        WriteSegment(output, JpegMarker.DefineQuantisationTable, tables);
        WriteFrame(output, 0x08, Selected);
        tables.AsSpan(0, 1 + Steps).Fill(1);
        tables[0] = Selected;
        WriteSegment(output, JpegMarker.DefineQuantisationTable, tables.AsSpan(0, 1 + Steps));
        WriteScan(output);
        await Assert.That(JpegQuality.TryEstimate(output.WrittenSpan, out var quality, cancellationToken)).IsTrue();
        await Assert.That(quality).IsEqualTo(HighestQuality);
    }

    /// <summary>Checks the nearest-sum tie break and upper clamp without assuming a particular encoder.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after checking the custom tables.</returns>
    [Test]
    public async Task TryEstimate_CustomTables_ChoosesClosestReference(CancellationToken cancellationToken)
    {
        const int LowerQuality = 99;
        var entries = new byte[1 + Steps];
        entries.AsSpan(1).Fill(1);
        entries[1] = 0x0C;
        var jpeg = Header(entries, precision: 0x08, selector: 0);
        await Assert.That(JpegQuality.TryEstimate(jpeg.WrittenSpan, out var actual, cancellationToken)).IsTrue();
        await Assert.That(actual).IsEqualTo(LowerQuality);

        entries[1] = 0x0B;
        jpeg = Header(entries, precision: 0x08, selector: 0);
        await Assert.That(JpegQuality.TryEstimate(jpeg.WrittenSpan, out actual, cancellationToken)).IsTrue();
        await Assert.That(actual).IsEqualTo(HighestQuality);

        var wide = new byte[1 + (Steps * sizeof(ushort))];
        wide.AsSpan().Fill(byte.MaxValue);
        wide[0] = WideSelector;
        jpeg = Header(wide, precision: 0x0C, selector: 0);
        await Assert.That(JpegQuality.TryEstimate(jpeg.WrittenSpan, out actual, cancellationToken)).IsTrue();
        await Assert.That(actual).IsEqualTo(1);
    }

    /// <summary>Checks unavailable and malformed headers without throwing on input data.</summary>
    /// <param name="hex">The invalid JPEG header bytes.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>A task that completes when the missing result is verified.</returns>
    [Test]
    [Arguments("")]
    [Arguments("FFD8")]
    [Arguments("FFD8FF")]
    [Arguments("FFD8FFFF")]
    [Arguments("FFD8FF00")]
    [Arguments("FFD8FFD9")]
    [Arguments("FFD8FFDB")]
    [Arguments("FFD8FFDB0001")]
    [Arguments("FFD8FFDB0002")]
    [Arguments("FFD8FFDB000301")]
    [Arguments("FFD8FFDB000330")]
    [Arguments("FFD8FFDB004401")]
    [Arguments("FFD8FFC3000B080001000101011100FFDA0008010100003F00")]
    [Arguments("FFD8FFC0000B080001000101011100FFC0000B080001000101011100FFDA0008010100003F00")]
    [Arguments("FFD8FFC0000B080001000101011104FFDA0008010100003F00")]
    [Arguments("FFD8FFDA0008010100003F00")]
    [Arguments("FFD8FFDA000200")]
    public async Task TryEstimate_UnreadableHeader_ReturnsFalse(string hex, CancellationToken cancellationToken)
    {
        await Assert.That(JpegQuality.TryEstimate(Convert.FromHexString(hex), out var quality, cancellationToken)).IsFalse();
        await Assert.That(quality).IsEqualTo(0);
    }

    /// <summary>Checks that a missing, forbidden, or zero-valued primary table cannot supply an estimate.</summary>
    /// <param name="framePrecision">The sample precision in the frame header.</param>
    /// <param name="selector">The selected destination table.</param>
    /// <param name="wide">Whether the source table is sixteen bits.</param>
    /// <param name="sample">The entry value in the table.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>A task that completes when the estimate is rejected.</returns>
    [Test]
    [Arguments(0x08, 0, true, 1)]
    [Arguments(0x08, 1, false, 1)]
    [Arguments(0x08, 0, false, 0)]
    [Arguments(0x0C, 0, true, 0)]
    [Arguments(0x09, 0, false, 1)]
    public async Task TryEstimate_UnusablePrimaryTable_ReturnsFalse(byte framePrecision, byte selector, bool wide, byte sample, CancellationToken cancellationToken)
    {
        var table = new byte[1 + (Steps * (wide ? sizeof(ushort) : 1))];
        table.AsSpan(1).Fill(sample);
        table[0] = wide ? WideSelector : (byte)0;
        var jpeg = Header(table, framePrecision, selector);
        await Assert.That(JpegQuality.TryEstimate(jpeg.WrittenSpan, out var actual, cancellationToken)).IsFalse();
        await Assert.That(actual).IsEqualTo(0);
    }

    /// <summary>Checks cancellation before any marker is read.</summary>
    /// <returns>A task that completes when the cancellation is observed.</returns>
    [Test]
    public async Task TryEstimate_PreCancelled_Throws()
    {
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(() => JpegQuality.TryEstimate([], out _, cancellationToken)).Throws<OperationCanceledException>();
    }

    /// <summary>Exercises truncation and arbitrary marker bytes without escaping the input span.</summary>
    /// <param name="cancellationToken">Cancels fuzzing.</param>
    /// <returns>A task that completes after the bounded generated cases.</returns>
    [Test]
    public async Task TryEstimate_GeneratedMarkers_ReturnsOnlyBoundedEstimates(CancellationToken cancellationToken)
    {
        const int MaximumBytes = 384;
        const int Iterations = 512;
        var tested = 0;
        Gen.Int[sizeof(ushort), MaximumBytes].SelectMany(static length => Gen.Byte.Array[length]).Sample(
            jpeg =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                jpeg[0] = 0xFF;
                jpeg[1] = 0xD8;
                tested++;
                return JpegQuality.TryEstimate(jpeg, out var quality, cancellationToken) ? quality is >= 1 and <= 0x64 : quality == 0;
            },
            seed: "0000007mYRGG",
            iter: Iterations,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(Iterations);
    }

    /// <summary>Checks byte and big-endian word SIMD totals against generated integer values.</summary>
    /// <param name="wide">Whether to generate sixteen-bit entries.</param>
    /// <param name="cancellationToken">Cancels fuzzing.</param>
    /// <returns>A task that completes after the generated tables have been checked.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Sum_GeneratedTables_UsesUnsignedEntriesAndRejectsZero(bool wide, CancellationToken cancellationToken)
    {
        const int Iterations = 160;
        var maximum = wide ? ushort.MaxValue : byte.MaxValue;
        var tested = 0;
        Gen.Int[0, maximum].Array[Steps].Sample(
            values =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return SumMatches(values, wide);
            },
            seed: "0000007mYRGG",
            iter: Iterations,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(Iterations);
    }

    /// <summary>Serializes generated values in wire order and compares against a sum of the original integers.</summary>
    /// <param name="values">The generated unsigned samples.</param>
    /// <param name="wide">Whether the samples use two bytes.</param>
    /// <returns>Whether the total agrees, accounting for invalid zero entries.</returns>
    private static bool SumMatches(int[] values, bool wide)
    {
        var bytes = new byte[Steps * (wide ? sizeof(ushort) : 1)];
        for (var index = 0; index < values.Length; index++)
        {
            if (wide)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(index * sizeof(ushort)), (ushort)values[index]);
            }
            else
            {
                bytes[index] = (byte)values[index];
            }
        }

        var reference = values.AsSpan().Contains(0) ? 0 : values.Sum();
        return JpegQualityScale.Sum(bytes, vectorized: false) == reference && JpegQualityScale.Sum(bytes, vectorized: true) == reference;
    }

    /// <summary>Builds a header with a single DQT and no entropy data.</summary>
    /// <param name="table">The complete DQT payload.</param>
    /// <param name="precision">The frame sample precision.</param>
    /// <param name="selector">The frame table selector.</param>
    /// <returns>The header through the end of SOS.</returns>
    private static ArrayBufferWriter<byte> Header(ReadOnlySpan<byte> table, byte precision, byte selector)
    {
        var output = new ArrayBufferWriter<byte>();
        output.Write<byte>([0xFF, 0xD8]);
        WriteSegment(output, JpegMarker.DefineQuantisationTable, table);
        WriteFrame(output, precision, selector);
        WriteScan(output);
        return output;
    }

    /// <summary>Writes an extended discrete cosine transform frame with one component.</summary>
    /// <param name="output">The JPEG writer.</param>
    /// <param name="precision">The frame sample precision.</param>
    /// <param name="selector">The frame table selector.</param>
    private static void WriteFrame(ArrayBufferWriter<byte> output, byte precision, byte selector) =>
        WriteSegment(output, JpegMarker.StartOfFrame1, [precision, 0, 1, 0, 1, 1, 1, 0x11, selector]);

    /// <summary>Writes a sequential single-component scan header.</summary>
    /// <param name="output">The JPEG writer.</param>
    private static void WriteScan(ArrayBufferWriter<byte> output) => WriteSegment(output, JpegMarker.StartOfScan, [1, 1, 0, 0, 0x3F, 0]);

    /// <summary>Writes a JPEG length-prefixed marker and its payload.</summary>
    /// <param name="output">The JPEG writer.</param>
    /// <param name="marker">The marker code.</param>
    /// <param name="payload">The marker segment payload.</param>
    private static void WriteSegment(ArrayBufferWriter<byte> output, JpegMarker marker, ReadOnlySpan<byte> payload)
    {
        JpegEncoderMarkers.WriteSegmentPrefix(output, marker, payload.Length);
        output.Write(payload);
    }
}
