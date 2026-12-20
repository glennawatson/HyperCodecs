// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using HyperCodecs.Audio;

namespace HyperCodecs.Containers;

/// <summary>Writes RIFF/WAVE format and data headers and the RF64 size extension.</summary>
internal static class WaveFileHeader
{
    /// <summary>The bytes sufficient for any supported file header.</summary>
    internal const int Capacity = FileSize + Size64Chunk + ChunkSize + ExtendedSize + FactChunk + ChunkSize;

    /// <summary>The bytes for a chunk identifier and length.</summary>
    internal const int ChunkSize = 8;

    /// <summary>The position of the chunk length after the identifier.</summary>
    internal const int LengthOffset = 4;

    /// <summary>The size of the fixed part of a ds64 chunk body.</summary>
    internal const int Size64Payload = 28;

    /// <summary>The position of the data size in a ds64 chunk body.</summary>
    internal const int DataSize64Offset = 8;

    /// <summary>The position of the overflow table length in a ds64 chunk body.</summary>
    internal const int SizeTableCountOffset = 24;

    /// <summary>The file prefix through the WAVE form identifier.</summary>
    internal const int FileSize = 12;

    /// <summary>The channel count field in the format body.</summary>
    internal const int ChannelsOffset = 2;

    /// <summary>The sample rate field in the format body.</summary>
    internal const int RateOffset = 4;

    /// <summary>The bits per sample field in the format body.</summary>
    internal const int BitsOffset = 14;

    /// <summary>The WAVE tag for integer PCM.</summary>
    internal const int PcmTag = 1;

    /// <summary>The WAVE tag for floating-point PCM.</summary>
    internal const int FloatTag = 3;

    /// <summary>The WAVE tag for G.711 A-law.</summary>
    internal const int ALawTag = 6;

    /// <summary>The WAVE tag for G.711 mu-law.</summary>
    internal const int MuLawTag = 7;

    /// <summary>The WAVE tag for an extensible format.</summary>
    internal const int ExtensibleTag = 0xFFFE;

    /// <summary>The subtype UUID field in the extensible format body.</summary>
    internal const int SubtypeOffset = 24;

    /// <summary>The size of the legacy PCM format body.</summary>
    internal const int PcmSize = 16;

    /// <summary>The size of the extensible format body.</summary>
    internal const int ExtendedSize = 40;

    /// <summary>The bits in one byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The bytes for a ds64 chunk with no overflow rows.</summary>
    private const int Size64Chunk = ChunkSize + Size64Payload;

    /// <summary>The bytes for a fact chunk including the frame count.</summary>
    private const int FactChunk = ChunkSize + sizeof(uint);

    /// <summary>The average bytes per second field in the format body.</summary>
    private const int RateBytesOffset = 8;

    /// <summary>The block alignment field in the format body.</summary>
    private const int FrameBytesOffset = 12;

    /// <summary>The extra format length field in WAVEFORMATEX.</summary>
    private const int ExtraSizeOffset = 16;

    /// <summary>The number of significant bits in the extensible format body.</summary>
    private const int ValidBitsOffset = 18;

    /// <summary>The speaker positions field in the extensible format body.</summary>
    private const int MaskOffset = 20;

    /// <summary>The number of sample frames field in the ds64 chunk body.</summary>
    private const int Samples64Offset = 16;

    /// <summary>The maximum channel count for the legacy format header.</summary>
    private const int Stereo = 2;

    /// <summary>The highest sample precision for the legacy PCM header.</summary>
    private const int NormalPcmBits = 16;

    /// <summary>Gets the suffix of the Microsoft WAVE subtype UUIDs after the subtype tag.</summary>
    internal static ReadOnlySpan<byte> SubtypeSuffix => [0, 0, 0, 0, 0x10, 0, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71];

    /// <summary>Gets the format tag of a format body, taking an extensible format's subtype when it is a Microsoft subtype.</summary>
    /// <param name="format">The format body, at least the 16 bytes of the plain header.</param>
    /// <returns>The tag; an extensible format whose subtype is not a Microsoft one gives <see cref="ExtensibleTag"/>.</returns>
    internal static int FormatTagOf(ReadOnlySpan<byte> format)
    {
        int code = BinaryPrimitives.ReadUInt16LittleEndian(format);
        const int Suffix = SubtypeOffset + sizeof(ushort);
        return code == ExtensibleTag && format.Length >= ExtendedSize && format[Suffix..ExtendedSize].SequenceEqual(SubtypeSuffix)
            ? BinaryPrimitives.ReadUInt16LittleEndian(format[SubtypeOffset..])
            : code;
    }

    /// <summary>Gets the uncompressed codec a format tag stands for.</summary>
    /// <param name="tag">The format tag.</param>
    /// <returns>The codec, or <see cref="MediaCodec.Unknown"/> for a compressed or unknown format.</returns>
    internal static MediaCodec UncompressedCodecOf(int tag) => tag switch
    {
        PcmTag => MediaCodec.Pcm,
        FloatTag => MediaCodec.PcmFloat,
        ALawTag => MediaCodec.ALaw,
        MuLawTag => MediaCodec.MuLaw,
        _ => MediaCodec.Unknown,
    };

    /// <summary>Validates a format and computes its fixed header fields.</summary>
    /// <param name="format">The input sample layout.</param>
    /// <returns>The prepared header layout.</returns>
    internal static WaveFileHeaderLayout Prepare(WaveEncodingFormat format)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(format.SampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(format.Channels);
        var coding = GetCoding(format.SampleFormat);
        var frameBytes = (long)format.Channels * (coding.Bits / ByteBits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frameBytes, ushort.MaxValue, nameof(format.Channels));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frameBytes * format.SampleRate, uint.MaxValue, nameof(format.SampleRate));
        if (format.ChannelMask != 0)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(BitOperations.PopCount(format.ChannelMask), format.Channels, nameof(format.ChannelMask));
        }

        return new(format, coding, (int)frameBytes, FormatLength(format, coding));
    }

    /// <summary>Writes the file prefix, choosing RF64 if the RIFF length cannot fit in 32 bits.</summary>
    /// <param name="target">The header buffer.</param>
    /// <param name="layout">The prepared format.</param>
    /// <param name="dataBytes">The payload size without the pad byte.</param>
    /// <returns>The bytes written.</returns>
    internal static int Write(Span<byte> target, in WaveFileHeaderLayout layout, long dataBytes)
    {
        var hasFact = layout.Coding.Tag != PcmTag;
        var headerBytes = FileSize + ChunkSize + layout.FormatLength + (hasFact ? FactChunk : 0) + ChunkSize;
        var riffBytes = (ulong)dataBytes + (uint)(headerBytes - ChunkSize) + (ulong)(dataBytes & 1);
        var large = riffBytes >= uint.MaxValue;
        var formatAt = FileSize;
        (large ? "RF64"u8 : "RIFF"u8).CopyTo(target);
        BinaryPrimitives.WriteUInt32LittleEndian(target[LengthOffset..], large ? uint.MaxValue : (uint)riffBytes);
        "WAVE"u8.CopyTo(target[ChunkSize..]);
        if (large)
        {
            WriteSize64(target[formatAt..], riffBytes + Size64Chunk, dataBytes, layout.FrameBytes);
            headerBytes += Size64Chunk;
            formatAt += Size64Chunk;
        }

        Tag(target[formatAt..], "fmt "u8, (uint)layout.FormatLength);
        WriteFormat(target[(formatAt + ChunkSize)..], layout);
        Finish(target[..headerBytes], layout.FrameBytes, dataBytes, hasFact, large);
        return headerBytes;
    }

    /// <summary>Writes the standard 16-byte PCM structure or its WAVEFORMATEX extension.</summary>
    /// <param name="body">Format payload after the WAVE fmt or AVI strf chunk header.</param>
    /// <param name="layout">The prepared format.</param>
    internal static void WriteFormat(Span<byte> body, in WaveFileHeaderLayout layout)
    {
        var format = layout.Format;
        var coding = layout.Coding;
        var extended = layout.FormatLength == ExtendedSize;
        BinaryPrimitives.WriteUInt16LittleEndian(body, extended ? (ushort)ExtensibleTag : coding.Tag);
        BinaryPrimitives.WriteUInt16LittleEndian(body[ChannelsOffset..], (ushort)format.Channels);
        BinaryPrimitives.WriteUInt32LittleEndian(body[RateOffset..], (uint)format.SampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(body[RateBytesOffset..], (uint)format.SampleRate * (uint)layout.FrameBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(body[FrameBytesOffset..], (ushort)layout.FrameBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(body[BitsOffset..], coding.Bits);
        if (layout.FormatLength > PcmSize)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(body[ExtraSizeOffset..], extended ? (ushort)(ExtendedSize - ValidBitsOffset) : (ushort)0);
        }

        if (!extended)
        {
            return;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(body[ValidBitsOffset..], coding.Bits);
        BinaryPrimitives.WriteUInt32LittleEndian(body[MaskOffset..], format.ChannelMask);
        BinaryPrimitives.WriteUInt16LittleEndian(body[SubtypeOffset..], coding.Tag);
        SubtypeSuffix.CopyTo(body[(SubtypeOffset + sizeof(ushort))..]);
    }

    /// <summary>Writes the EBU Tech 3306 §3.4 size extension without a supplementary chunk table.</summary>
    /// <param name="target">The size chunk start.</param>
    /// <param name="riffBytes">The updated RIFF size including the size extension.</param>
    /// <param name="dataBytes">The payload size.</param>
    /// <param name="frameBytes">The bytes per frame.</param>
    private static void WriteSize64(Span<byte> target, ulong riffBytes, long dataBytes, int frameBytes)
    {
        Tag(target, "ds64"u8, Size64Payload);
        var body = target[ChunkSize..];
        BinaryPrimitives.WriteUInt64LittleEndian(body, riffBytes);
        BinaryPrimitives.WriteInt64LittleEndian(body[DataSize64Offset..], dataBytes);
        BinaryPrimitives.WriteInt64LittleEndian(body[Samples64Offset..], dataBytes / frameBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(body[SizeTableCountOffset..], 0);
    }

    /// <summary>Writes the fact chunk for non-PCM and ends the prefix with the data chunk header.</summary>
    /// <param name="header">The complete file prefix.</param>
    /// <param name="frameBytes">The number of bytes in one interleaved frame.</param>
    /// <param name="dataBytes">The payload size.</param>
    /// <param name="hasFact">Whether the format requires a fact chunk.</param>
    /// <param name="large">Whether RF64 supplies the real sizes.</param>
    private static void Finish(Span<byte> header, int frameBytes, long dataBytes, bool hasFact, bool large)
    {
        var dataAt = header.Length - ChunkSize;
        if (hasFact)
        {
            var fact = header[(dataAt - FactChunk)..];
            Tag(fact, "fact"u8, sizeof(uint));
            BinaryPrimitives.WriteUInt32LittleEndian(fact[ChunkSize..], large ? uint.MaxValue : (uint)(dataBytes / frameBytes));
        }

        Tag(header[dataAt..], "data"u8, large ? uint.MaxValue : (uint)dataBytes);
    }

    /// <summary>Writes the RIFF identifier and length without a temporary buffer.</summary>
    /// <param name="target">The chunk header.</param>
    /// <param name="name">The four bytes of the chunk identifier.</param>
    /// <param name="size">The payload size without padding.</param>
    private static void Tag(Span<byte> target, ReadOnlySpan<byte> name, uint size)
    {
        name.CopyTo(target);
        BinaryPrimitives.WriteUInt32LittleEndian(target[LengthOffset..], size);
    }

    /// <summary>Chooses the legacy or extensible format body.</summary>
    /// <param name="format">The sample layout.</param>
    /// <param name="coding">The WAVE tag and sample size.</param>
    /// <returns>The format payload size.</returns>
    private static int FormatLength(WaveEncodingFormat format, WaveFileHeaderSampleCoding coding)
    {
        if (format.ChannelMask != 0 || format.Channels > Stereo || (coding.Tag == PcmTag && coding.Bits > NormalPcmBits))
        {
            return ExtendedSize;
        }

        return coding.Tag == PcmTag ? PcmSize : ValidBitsOffset;
    }

    /// <summary>Gets the WAVE representation of a supported sample format.</summary>
    /// <param name="format">The requested sample format.</param>
    /// <returns>The coding tag and bits per sample.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The representation has no supported WAVE tag.</exception>
    private static WaveFileHeaderSampleCoding GetCoding(WaveSampleFormat format) => format switch
    {
        WaveSampleFormat.Pcm8 => new(PcmTag, ByteBits),
        WaveSampleFormat.Pcm16 => new(PcmTag, sizeof(short) * ByteBits),
        WaveSampleFormat.Pcm24 => new(PcmTag, (sizeof(short) + sizeof(byte)) * ByteBits),
        WaveSampleFormat.Pcm32 => new(PcmTag, sizeof(int) * ByteBits),
        WaveSampleFormat.Float32 => new(FloatTag, sizeof(float) * ByteBits),
        WaveSampleFormat.Float64 => new(FloatTag, sizeof(double) * ByteBits),
        WaveSampleFormat.ALaw => new(ALawTag, ByteBits),
        WaveSampleFormat.MuLaw => new(MuLawTag, ByteBits),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };
}
