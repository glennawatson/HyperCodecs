// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies T.801 local fragment ordering, borrowing and bounds checks.</summary>
public sealed class Jpeg2000FragmentTests
{
    /// <summary>Checks the direct native decode path and that supplied scratch space is unused.</summary>
    /// <param name="split">Whether to split inside the SOC marker.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GetFileMetadata_AdjacentFragments_BorrowsInput(bool split, CancellationToken token)
    {
        var raw = CreateRaw(token);
        var file = JpxFragmentInput.Wrap(raw, split ? 1 : raw.Length, false);
        Span<byte> scratch = [byte.MaxValue];
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, scratch, token);
        var borrowed = file.AsSpan().Overlaps(metadata.Codestream) && metadata.Codestream.SequenceEqual(raw);
        var scratchSize = Jpeg2000Decoder.GetCodestreamScratchByteCount(file, token);
        var samples = new int[1];
        var size = Jpeg2000Decoder.DecodePlanar(file, samples, token).Size;
        await Assert.That(borrowed && scratch[0] == byte.MaxValue && metadata.IsJpx && metadata.Size == size).IsTrue();
        await Assert.That(scratchSize).IsEqualTo(0);
        await Assert.That(samples[0]).IsEqualTo(0);
    }

    /// <summary>Renders a grayscale JPX whose consecutive fragments split the codestream signature.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task tracking the decoded RGBA sample.</returns>
    [Test]
    public async Task Load_AdjacentJpxFragments_RendersDeclaredGrayscale(CancellationToken token)
    {
        const byte Midpoint = 128;
        var raw = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Grayscale]);
        var file = JpxFragmentInput.Wrap(raw, 1, false, defaults.WrittenSpan);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Pixels.Span.SequenceEqual([Midpoint, Midpoint, Midpoint, byte.MaxValue])).IsTrue();
    }

    /// <summary>Reads size and colour when a JPX codestream crosses nonadjacent media boxes.</summary>
    /// <param name="split">The codestream byte offset of the fragment boundary.</param>
    /// <param name="token">Cancels parsing and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(sizeof(uint) + 1)]
    [Arguments(sizeof(uint) + sizeof(ushort) + 1)]
    public async Task Load_ScatteredJpxFragments_RendersDeclaredGrayscale(int split, CancellationToken token)
    {
        const byte Midpoint = 128;
        var raw = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Grayscale]);
        var file = JpxFragmentInput.Wrap(raw, split, true, defaults.WrittenSpan);

        var destination = new byte[ImageSize.PixelBytes + 1];
        destination[^1] = 1;
        var size = ImageDecoders.Decode(file, destination, token);
        var image = ImageDecoders.Load(file, token);
        await Assert.That(size).IsEqualTo(new(1, 1));
        await Assert.That(destination.AsSpan(0, ImageSize.PixelBytes).SequenceEqual([Midpoint, Midpoint, Midpoint, byte.MaxValue])).IsTrue();
        await Assert.That(image.Pixels.Span.SequenceEqual(destination.AsSpan(0, ImageSize.PixelBytes))).IsTrue();
        await Assert.That(destination[^1]).IsEqualTo((byte)1);
    }

    /// <summary>Reads a fragmented size marker with more component records than fit in the stack buffer.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ScatteredComponentRecords_ReadsCompleteMarker(CancellationToken token)
    {
        const int Components = 9;
        Span<Jpeg2000SamplePrecision> precisions = stackalloc Jpeg2000SamplePrecision[Components];
        precisions.Fill(new(Jpeg2000SamplePrecision.ByteBits, false));
        var raw = JpxMetadataInput.Codestream(precisions, token);
        var file = JpxFragmentInput.Wrap(raw, sizeof(ulong), true);

        await Assert.That(ImageDecoders.GetSize(file, token)).IsEqualTo(new(1, 1));
    }

    /// <summary>Rejects fragment tables that reconstruct only part of the mandatory codestream header.</summary>
    /// <param name="length">The bytes retained from the starting markers.</param>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(sizeof(uint))]
    [Arguments(sizeof(uint) + sizeof(ushort) + 1)]
    public async Task GetSize_TruncatedScatteredSizeMarker_RejectsData(int length, CancellationToken token)
    {
        var raw = CreateRaw(token);
        var file = JpxFragmentInput.Wrap(raw.AsSpan(0, length), 1, true);

        await Assert.That(() => ImageDecoders.GetSize(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Assembles detached fragments in list order despite their reversed file order.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_ScatteredFragments_AssemblesIntoCallerBuffer(CancellationToken token)
    {
        var raw = CreateRaw(token);
        var file = JpxFragmentInput.Wrap(raw, 1, true);
        var scratchSize = Jpeg2000Decoder.GetCodestreamScratchByteCount(file, token);
        var scratch = new byte[scratchSize + 1];
        scratch[^1] = byte.MaxValue;
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, scratch, token);
        var assembled = metadata.Codestream.SequenceEqual(raw) && scratch.AsSpan().Overlaps(metadata.Codestream);
        var samples = new int[1];
        var decoded = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token).Size == metadata.Size && samples[0] == 0;
        await Assert.That(assembled && decoded && scratch[^1] == byte.MaxValue).IsTrue();
        await Assert.That(scratchSize).IsEqualTo(raw.Length);
    }

    /// <summary>Rejects a missing, undersized or overlapping buffer without mutating the file.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_ScatteredFragments_RequiresSeparateScratch(CancellationToken token)
    {
        var file = JpxFragmentInput.Wrap(CreateRaw(token), 1, true);
        var original = file.AsSpan().ToArray();
        await Assert.That(() => Read(file, token)).Throws<NotSupportedException>();
        await Assert.That(() => Read(file, [], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Read(file, file, token)).Throws<ArgumentException>();
        await Assert.That(file.AsSpan().SequenceEqual(original)).IsTrue();
    }

    /// <summary>Rejects corrupt counts, ranges and external references before touching scratch.</summary>
    /// <param name="kind">The fragment field to change, relative to the count.</param>
    /// <param name="external">Whether the mutation names an external resource.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(sizeof(ushort), false)]
    [Arguments(sizeof(ushort) + sizeof(ulong), false)]
    [Arguments(sizeof(ushort) + sizeof(ulong) + sizeof(uint), true)]
    public async Task GetCodestreamScratchByteCount_InvalidEntry_RejectsFile(int kind, bool external, CancellationToken token)
    {
        var file = JpxFragmentInput.Wrap(CreateRaw(token), 1, true);
        var list = file.AsSpan().IndexOf("flst"u8) + sizeof(uint);
        file[list + kind] = byte.MaxValue;
        if (external)
        {
            await Assert.That(() => Jpeg2000Decoder.GetCodestreamScratchByteCount(file, token)).Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(() => Jpeg2000Decoder.GetCodestreamScratchByteCount(file, token)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Rejects missing, extra or empty fragment lists.</summary>
    /// <param name="wrongType">Whether the child box is not a fragment list.</param>
    /// <param name="count">The list's declared entry count.</param>
    /// <param name="extra">Whether to add a second child.</param>
    /// <param name="token">Cancels fragment validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, 1, false)]
    [Arguments(false, 1, true)]
    [Arguments(false, 0, false)]
    [Arguments(false, -1, false)]
    public async Task ReadFragments_MalformedTable_RejectsData(bool wrongType, int count, bool extra, CancellationToken token)
    {
        var table = new ArrayBufferWriter<byte>();
        var list = new byte[count < 0 ? 0 : sizeof(ushort) + (count * JpxFragmentInput.EntrySize)];
        if (count >= 0)
        {
            BinaryPrimitives.WriteUInt16BigEndian(list, (ushort)count);
        }

        Jp2OpacityInput.WriteBox(table, wrongType ? "free"u8 : "flst"u8, list);
        if (extra)
        {
            Jp2OpacityInput.WriteBox(table, "free"u8, []);
        }

        await Assert.That(() => Jpeg2000Fragments.Read([], table.WrittenSpan, token, out _).Length).Throws<InvalidDataException>();
    }

    /// <summary>Rejects overlapping fragment records whose logical output cannot fit in a span.</summary>
    /// <param name="token">Cancels fragment validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadFragments_CombinedLengthOverflows_RejectsData(CancellationToken token)
    {
        const int FragmentBytes = ushort.MaxValue + 1;
        const int FragmentCount = (int.MaxValue / FragmentBytes) + 1;
        var list = new byte[sizeof(ushort) + (FragmentCount * JpxFragmentInput.EntrySize)];
        BinaryPrimitives.WriteUInt16BigEndian(list, FragmentCount);
        for (var offset = sizeof(ushort); offset < list.Length; offset += JpxFragmentInput.EntrySize)
        {
            BinaryPrimitives.WriteUInt32BigEndian(list.AsSpan(offset + sizeof(ulong)), FragmentBytes);
        }

        var table = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(table, "flst"u8, list);
        var data = new byte[FragmentBytes];
        await Assert.That(() => Jpeg2000Fragments.Read(data, table.WrittenSpan, token, out _).Length).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a fragment list whose total payload is empty.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetCodestreamScratchByteCount_EmptyCodestream_RejectsData(CancellationToken token)
    {
        var file = JpxFragmentInput.Wrap([], 0, false);
        await Assert.That(() => Jpeg2000Decoder.GetCodestreamScratchByteCount(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts every byte boundary and rejects a fragment that runs past the end of the file.</summary>
    /// <param name="token">Cancels generation and parsing.</param>
    [Test]
    public void GetFileMetadata_VaryingSplitAndRanges_PreservesCodestream(CancellationToken token)
    {
        const int Cases = 300;
        var raw = CreateRaw(token);
        var scratch = new byte[raw.Length];
        Gen.Int[1, raw.Length - 1].Select(Gen.Bool).Sample((split, reverse) => CheckSplit(raw, scratch, split, reverse, token), iter: Cases, threads: 1);
    }

    /// <summary>Gets a one-sample codestream.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The encoded native sample.</returns>
    private static byte[] CreateRaw(CancellationToken token) => JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, true)], token);

    /// <summary>Reads the codestream without scratch for exception tests.</summary>
    /// <param name="file">The JPX bytes.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The codestream length.</returns>
    private static int Read(byte[] file, CancellationToken token) => Jpeg2000Decoder.GetFileMetadata(file, token).Codestream.Length;

    /// <summary>Reads the codestream with scratch for exception tests.</summary>
    /// <param name="file">The JPX bytes.</param>
    /// <param name="scratch">The assembly buffer.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The codestream length.</returns>
    private static int Read(byte[] file, byte[] scratch, CancellationToken token) => Jpeg2000Decoder.GetFileMetadata(file, scratch, token).Codestream.Length;

    /// <summary>Verifies reconstruction and then moves the last fragment to the end of the input.</summary>
    /// <param name="raw">The reference codestream.</param>
    /// <param name="scratch">Reusable reconstruction storage.</param>
    /// <param name="split">The byte at which to split the stream.</param>
    /// <param name="reverse">Whether to store the last fragment first.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>Whether both valid and invalid input behaved as expected.</returns>
    private static bool CheckSplit(byte[] raw, byte[] scratch, int split, bool reverse, CancellationToken token)
    {
        var file = JpxFragmentInput.Wrap(raw, split, reverse);
        var size = Jpeg2000Decoder.GetCodestreamScratchByteCount(file, token);
        if (size != (reverse ? raw.Length : 0) || !Jpeg2000Decoder.GetFileMetadata(file, scratch, token).Codestream.SequenceEqual(raw))
        {
            return false;
        }

        var last = file.AsSpan().IndexOf("flst"u8) + sizeof(uint) + sizeof(ushort) + JpxFragmentInput.EntrySize;
        BinaryPrimitives.WriteUInt64BigEndian(file.AsSpan(last), (ulong)file.Length);
        try
        {
            _ = Jpeg2000Decoder.GetCodestreamScratchByteCount(file, token);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }
}
