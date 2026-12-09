// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Audio;
using HyperCodecs.Containers;

namespace HyperCodecs.Tests;

/// <summary>Verifies RIFF's 32-bit limit and RF64 size resolution.</summary>
public sealed class WaveRf64Tests
{
    /// <summary>The sample rate in the reference files.</summary>
    private const int Rate = 8_000;

    /// <summary>Checks the boundary where adding the RIFF header would overflow a legacy file.</summary>
    /// <param name="size">The raw data bytes with no pad.</param>
    /// <param name="large">Whether the file must use RF64.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(4_294_967_258L, false)]
    [Arguments(4_294_967_259L, true)]
    [Arguments(4_294_967_297L, true)]
    public async Task WriteHeader_RiffBoundary_UsesCorrectLengthFields(long size, bool large)
    {
        const int Ds64Body = 20;
        const int RiffHeader = 8;
        const int RiffSizeAt = 4;
        const int SampleCountOffset = 16;
        var output = new byte[WaveFileHeader.Capacity];
        var layout = WaveFileHeader.Prepare(new(Rate, 1, WaveSampleFormat.Pcm8));
        var prefix = WaveFileHeader.Write(output, layout, size);
        var riffSize = size + (size & 1) + prefix - RiffHeader;
        var fileSize = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(RiffSizeAt));
        await Assert.That(output.AsSpan(0, sizeof(uint)).SequenceEqual(large ? "RF64"u8 : "RIFF"u8)).IsTrue();
        await Assert.That(fileSize).IsEqualTo(large ? uint.MaxValue : (uint)riffSize);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(prefix - sizeof(uint)))).IsEqualTo(large ? uint.MaxValue : (uint)size);
        if (!large)
        {
            return;
        }

        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(output.AsSpan(Ds64Body))).IsEqualTo(riffSize);
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(output.AsSpan(Ds64Body + sizeof(long)))).IsEqualTo(size);
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(output.AsSpan(Ds64Body + SampleCountOffset))).IsEqualTo(size);
    }

    /// <summary>Confirms the public stream path selects RF64 before trying to copy any sample bytes.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task StreamEncode_LargeFloatInput_WritesRf64AndReportsTruncation(CancellationToken token)
    {
        const int FactSamples = 82;
        const long Frames = 4_294_967_297;
        await using var source = new MemoryStream();
        await using var output = new MemoryStream();
        await Assert.That(() => WaveEncoder.Encode(source, Frames, new(Rate, 1, WaveSampleFormat.Float32), output, token)).Throws<EndOfStreamException>();
        var file = output.ToArray();
        await Assert.That(file.AsSpan(0, sizeof(uint)).SequenceEqual("RF64"u8)).IsTrue();
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(FactSamples))).IsEqualTo(uint.MaxValue);
    }

    /// <summary>Reads extended WAVE files with both data and auxiliary sizes stored in ds64.</summary>
    /// <param name="broadcast">Whether to use the ITU BW64 variant.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Open_OverflowChunk_ReadsOnlyDeclaredAudio(bool broadcast)
    {
        const int Extra = 3;
        var file = MakeOverflowFile();
        if (broadcast)
        {
            const int DummyOffset = 36;
            "BW64"u8.CopyTo(file);
            file.AsSpan(DummyOffset, sizeof(long)).Clear();
        }
        else
        {
            const int RiffLengthAt = 4;
            const int ChunkHeader = 8;
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(RiffLengthAt), (uint)(file.Length - ChunkHeader));
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(file.Length - sizeof(short) - sizeof(uint)), sizeof(short));
        }

        var tail = new byte[file.Length + Extra];
        file.AsSpan().CopyTo(tail);
        await using var stream = new MemoryStream(tail);
        using var wave = Required.Value(WaveContainer.TryOpen(stream));
        var packet = new MediaPacket();
        await Assert.That(wave.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.SequenceEqual(file.AsSpan(file.Length - sizeof(short)))).IsTrue();
        await Assert.That(wave.ReadPacket(packet)).IsFalse();
        await Assert.That(stream.Position).IsEqualTo((long)file.Length);
    }

    /// <summary>Rejects incomplete or inconsistent RF64 size tables without seeking outside the form.</summary>
    /// <param name="offset">A field to corrupt.</param>
    /// <param name="replacement">The replacement byte.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(12, 0)]
    [Arguments(16, 27)]
    [Arguments(20, 0)]
    [Arguments(35, 255)]
    [Arguments(44, 0)]
    [Arguments(44, 2)]
    [Arguments(48, 0)]
    [Arguments(59, 127)]
    public async Task Open_InvalidRf64Sizes_LeavesStreamAtStart(int offset, int replacement)
    {
        var file = MakeOverflowFile();
        file[offset] = (byte)replacement;
        await using var stream = new MemoryStream(file);
        using var wave = WaveContainer.TryOpen(stream);
        await Assert.That(wave).IsNull();
        await Assert.That(stream.Position).IsEqualTo(0);
    }

    /// <summary>Resolves each size exactly once even when the ds64 table order differs from the chunks.</summary>
    /// <param name="token">Cancels the generated checks.</param>
    /// <returns>The generated check.</returns>
    [Test]
    public Task SizeTable_ShuffledRows_ResolvesEachChunkOnce(CancellationToken token)
    {
        const int Iterations = 96;
        const string Seed = "0N0XIzNsQ0O2";
        uint[] identifiers = [0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07];
        return Gen.Shuffle(identifiers).SampleAsync(rows => CheckTableAsync(rows, token), seed: Seed, iter: Iterations, threads: 1);
    }

    /// <summary>Returns to the payload if the file changes and an overflow entry can no longer be read.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task SizeTable_TruncatedRow_ReturnsNoSize()
    {
        await using var table = new MemoryStream([1]);
        table.Position = 1;
        var sizes = new WaveRf64Sizes(1, 0, 0, 1);
        WaveExtendedSizesTableCursor cursor = default;
        await Assert.That(WaveExtendedSizes.ReadChunkSize(table, sizes, 1, ref cursor)).IsEqualTo(-1L);
        await Assert.That(table.Position).IsEqualTo(1);
    }

    /// <summary>Reads a shuffled overflow table in chunk order and checks the stream position.</summary>
    /// <param name="rows">The shuffled identifiers.</param>
    /// <param name="token">Cancels the checks.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task CheckTableAsync(uint[] rows, CancellationToken token)
    {
        const int Row = sizeof(uint) + sizeof(long);
        const long Huge = 1L + uint.MaxValue;
        var table = new byte[rows.Length * Row];
        for (var index = 0; index < rows.Length; index++)
        {
            var row = table.AsSpan(index * Row, Row);
            BinaryPrimitives.WriteUInt32LittleEndian(row, rows[index]);
            BinaryPrimitives.WriteInt64LittleEndian(row[sizeof(uint)..], Huge + rows[index]);
        }

        await using var stream = new MemoryStream(table);
        stream.Position = table.Length;
        var sizes = new WaveRf64Sizes(table.Length, 0, 0, (uint)rows.Length);
        WaveExtendedSizesTableCursor cursor = default;
        for (uint index = 0; index < rows.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            await Assert.That(WaveExtendedSizes.ReadChunkSize(stream, sizes, index, ref cursor)).IsEqualTo(Huge + index);
            await Assert.That(stream.Position).IsEqualTo((long)table.Length);
        }

        await Assert.That(WaveExtendedSizes.ReadChunkSize(stream, sizes, 0, ref cursor)).IsEqualTo(-1L);
    }

    /// <summary>Makes a small RF64 file with one table entry and two bytes of unsigned PCM.</summary>
    /// <returns>The hand-written file.</returns>
    private static byte[] MakeOverflowFile() =>
    [
        0x52, 0x46, 0x36, 0x34, 0xFF, 0xFF, 0xFF, 0xFF, 0x57, 0x41, 0x56, 0x45,
        0x64, 0x73, 0x36, 0x34, 0x28, 0, 0, 0, 0x60, 0, 0, 0, 0, 0, 0, 0,
        0x02, 0, 0, 0, 0, 0, 0, 0, 0x02, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0,
        0x4A, 0x55, 0x4E, 0x4B, 0x02, 0, 0, 0, 0, 0, 0, 0,
        0x4A, 0x55, 0x4E, 0x4B, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0,
        0x66, 0x6D, 0x74, 0x20, 0x10, 0, 0, 0, 1, 0, 1, 0,
        0x40, 0x1F, 0, 0, 0x40, 0x1F, 0, 0, 1, 0, 0x08, 0,
        0x64, 0x61, 0x74, 0x61, 0xFF, 0xFF, 0xFF, 0xFF, 0x80, 0xA7,
    ];
}
