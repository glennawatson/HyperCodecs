// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Dds;

namespace HyperCodecs.Tests;

/// <summary>Checks BC7 endpoints, partitions, index planes and DDS storage.</summary>
public sealed class DdsBc7Tests
{
    /// <summary>The number of blocks per mode, enough to exercise every partition.</summary>
    private const int Variants = 64;

    /// <summary>The DXGI format field of an extended DDS header.</summary>
    private const int FormatOffset = 128;

    /// <summary>The first texture block after the DDS and DX10 headers.</summary>
    private const int BlockOffset = 148;

    /// <summary>Checks integer rounding for ascending and descending channels in a two-bit palette.</summary>
    /// <param name="vectorized">Whether to interpolate multiple entries at a time.</param>
    /// <returns>A task representing the palette comparison.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Build_TwoBitPalette_InterpolatesEachChannel(bool vectorized)
    {
        const uint First = 0xFF20E000;
        const uint Last = 0x803020FF;
        const int PaletteSize = 4;
        ReadOnlySpan<uint> expected = [First, 0xD525A154, 0xAA2B5FAB, Last];
        Span<uint> actual = stackalloc uint[PaletteSize];
        DdsBc7Palette.Build(actual, First, Last, vectorized);
        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks byte-exact output against hashes from a separate, per-bit implementation of the BPTC tables.</summary>
    /// <param name="mode">The packed BC7 mode to exercise.</param>
    /// <param name="expected">The expected hash of all expanded blocks in order.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0, "10F3306DA37AA11817990159199D00736D7F81AB3A43A912114506206F2A200C")]
    [Arguments(1, "05F6B2DB7FA5815B495BF9A3FCE6345A5555D027531871848A7B7D40C5789694")]
    [Arguments(2, "29B34B67D70702B041D858C71AA1FECB2B3C3318DEE8F079E4101C1970E8DF1D")]
    [Arguments(3, "CB2DA5510A88CEC6DC183E69A5736D2F987FFD3880A546EEB5D6401E032EBEA7")]
    [Arguments(4, "C889E0B563DA3DCF5EC217C37D14F4F0AF14F6AD8B4274121961731750889C94")]
    [Arguments(5, "48269C01EA1DD16D8D2E019FFD0AE821D4819894D4703A9D193F7CAF4C480E6A")]
    [Arguments(6, "7E75994CA9077B3D084C9335E001E9FD97BA1F8C9B3DE539B378E9225EBD686A")]
    [Arguments(7, "A24F3403DADEF6038921716444CE958AF9480D775DD09FBE8A68DF82A07487B9")]
    public async Task Decode_AllBlockModesMatchReference(int mode, string expected)
    {
        const int BlockBytes = sizeof(ulong) + sizeof(ulong);
        const int PixelBytes = DdsBlockDecoder.DecodedLength;
        Span<byte> block = stackalloc byte[BlockBytes];
        var decoded = new byte[Variants * PixelBytes];
        for (var variant = 0; variant < Variants; variant++)
        {
            WriteVariant(block, mode, variant);
            DdsBc7Decoder.Decode(block, decoded.AsSpan(variant * PixelBytes), DdsBlockDecoder.RowBytes);
        }

        await Assert.That(Convert.ToHexString(SHA256.HashData(decoded))).IsEqualTo(expected);
    }

    /// <summary>Checks the reserved zero prefix and preservation of RGBA bytes for BC7 sRGB.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Decode_SrgbEdgeBlockAndReservedPrefix(CancellationToken token)
    {
        const uint Bc7Srgb = 99;
        ImageSize size = new(0x3, 0x2);
        var writer = new ArrayBufferWriter<byte>();
        var source = new byte[size.RedGreenBlueAlphaByteCount];
        source.AsSpan().Fill(byte.MaxValue);
        DdsImages.Encode(source, size, DdsEncoding.Bc7, writer, token);
        var encoded = writer.WrittenSpan.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(encoded.AsSpan(FormatOffset), Bc7Srgb);
        var destination = new byte[source.Length];
        await Assert.That(DdsImages.Decode(encoded, destination, token)).IsEqualTo(size);
        await Assert.That(destination.AsSpan().SequenceEqual(source)).IsTrue();
        encoded[BlockOffset] = 0;
        _ = DdsImages.Decode(encoded, destination, token);
        await Assert.That(destination.AsSpan().ContainsAnyExcept((byte)0)).IsFalse();
    }

    /// <summary>Checks mode 6 preserves every flat channel within one step, including on partial blocks.</summary>
    /// <param name="token">Cancels texture processing.</param>
    [Test]
    public void Encode_Mode6PreservesFlatColors(CancellationToken token)
    {
        const int Cases = 160;
        const int MaximumSize = 11;
        var samples = Gen.Select(Gen.Int[1, MaximumSize], Gen.Int[1, MaximumSize], Gen.UInt, static (width, height, color) => new FlatSample(new(width, height), color));
        samples.Sample(sample => RoundTripsFlatColor(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Checks whether the encoder retains both sides of a strong, inversely correlated RGBA gradient.</summary>
    /// <param name="token">Cancels texture processing.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Encode_Mode6PreservesOppositeEndpointChannels(CancellationToken token)
    {
        const int Edge = DdsBlockDecoder.Edge;
        const uint First = 0xFF00FFFF;
        const uint Second = 0x0000FE00;
        var pixels = new byte[DdsBlockDecoder.DecodedLength];
        for (var offset = 0; offset < pixels.Length; offset += sizeof(uint))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(pixels.AsSpan(offset), offset < DdsBlockDecoder.RowBytes ? First : Second);
        }

        var writer = new ArrayBufferWriter<byte>();
        DdsImages.Encode(pixels, new(Edge, Edge), DdsEncoding.Bc7, writer, token);
        var decoded = new byte[pixels.Length];
        _ = DdsImages.Decode(writer.WrittenSpan, decoded, token);
        await Assert.That(BuffersWithinOne(pixels, decoded)).IsTrue();
        const byte ModeSix = 0x40;
        await Assert.That(writer.WrittenSpan[BlockOffset]).IsEqualTo((byte)(ModeSix | (writer.WrittenSpan[BlockOffset] & 0x80)));
    }

    /// <summary>Generates deterministic blocks and covers every partition, rotation and index-plane selector.</summary>
    /// <param name="block">The complete block destination.</param>
    /// <param name="mode">The unary mode number.</param>
    /// <param name="variant">The partition and random field seed.</param>
    private static void WriteVariant(Span<byte> block, int mode, int variant)
    {
        const uint Multiplier = 1_664_525;
        const uint Increment = 1_013_904_223;
        const int Shift = 24;
        const int PartitionMaskModeZero = 0xF;
        const int PartitionMask = 0x3F;
        const int RotationAndSelection = 0b111;
        const int RotationOnly = 0b11;
        var random = (uint)((Variants * mode) + variant);
        for (var index = 0; index < block.Length; index++)
        {
            random = unchecked((random * Multiplier) + Increment);
            block[index] = (byte)(random >> Shift);
        }

        var mask = mode switch
        {
            0 => PartitionMaskModeZero,
            1 or 0x2 or 0x3 or 0x7 => PartitionMask,
            0x4 => RotationAndSelection,
            0x5 => RotationOnly,
            _ => 0,
        };
        var word = BinaryPrimitives.ReadUInt16LittleEndian(block);
        var unary = 1 << mode;
        var modeMask = (unary << 1) - 1;
        var shift = mode + 1;
        word = (ushort)((word & ~(modeMask | (mask << shift))) | unary | ((variant & mask) << shift));
        BinaryPrimitives.WriteUInt16LittleEndian(block, word);
    }

    /// <summary>Checks a flat block through the public DDS entry points.</summary>
    /// <param name="sample">The generated colour and texture size.</param>
    /// <param name="token">Cancels texture processing.</param>
    /// <returns>Whether each reconstructed channel lies within one byte value of the original.</returns>
    private static bool RoundTripsFlatColor(FlatSample sample, CancellationToken token)
    {
        var pixels = new byte[sample.Size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < pixels.Length; offset += sizeof(uint))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(pixels.AsSpan(offset), sample.Color);
        }

        var writer = new ArrayBufferWriter<byte>();
        DdsImages.Encode(pixels, sample.Size, DdsEncoding.Bc7, writer, token);
        var decoded = new byte[pixels.Length];
        return DdsImages.Decode(writer.WrittenSpan, decoded, token) == sample.Size && BuffersWithinOne(pixels, decoded);
    }

    /// <summary>Checks whether each byte in one buffer is within a single value of its counterpart.</summary>
    /// <param name="source">The source colour bytes.</param>
    /// <param name="decoded">The reconstructed colour bytes.</param>
    /// <returns>Whether every channel passes.</returns>
    private static bool BuffersWithinOne(ReadOnlySpan<byte> source, ReadOnlySpan<byte> decoded)
    {
        for (var index = 0; index < source.Length; index++)
        {
            if (Math.Abs(source[index] - decoded[index]) > 1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Describes a generated flat-colour texture.</summary>
    /// <param name="Size">The decoded dimensions.</param>
    /// <param name="Color">The packed RGBA colour.</param>
    private readonly record struct FlatSample(ImageSize Size, uint Color);
}
