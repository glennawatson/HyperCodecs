// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks entropy byte order, stuffing and alignment across writer buffer boundaries.</summary>
public sealed class JpegEntropyWriterTests
{
    /// <summary>The number of bits in one entropy byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The maximum length of both a Huffman code and a magnitude.</summary>
    private const int MaximumCode = 16;

    /// <summary>The maximum combined field width.</summary>
    private const int MaximumWidth = MaximumCode + MaximumCode;

    /// <summary>The number of generated code and magnitude fields per scan.</summary>
    private const int FieldsPerCase = 48;

    /// <summary>The number of generated scans.</summary>
    private const int Cases = 100;

    /// <summary>The deterministic seed for field lengths and bit contents.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>Checks finishing an empty segment without advancing the destination.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Finish_EmptySegment_DoesNotWrite()
    {
        var actual = WriteFields([], 1);
        await Assert.That(actual.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks raw words, stuffing in a full word, trailing stuffing and empty writes.</summary>
    /// <param name="bufferSize">The writer's pending byte capacity.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(17)]
    public async Task Write_WordAndTailStuffing_AgreeAtEveryBufferSize(int bufferSize)
    {
        ReadOnlySpan<Field> fields = [new(0x01020304U, MaximumWidth), new(0xFFFF31FFU, MaximumWidth), new(0U, 0), new(1U, 1)];
        ReadOnlySpan<byte> expected = [0x01, 0x02, 0x03, 0x04, 0xFF, 0x00, 0xFF, 0x00, 0x31, 0xFF, 0x00, 0xFF, 0x00];
        var actual = WriteFields(fields, bufferSize);
        await Assert.That(actual.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Separates two bit intervals, stuffing the padded entropy byte but not the marker.</summary>
    /// <param name="bufferSize">The writer's pending byte capacity.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(5)]
    public async Task Restart_PadsAndStuffsEntropyButNotMarker(int bufferSize)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new JpegEntropyWriter<IBufferWriter<byte>>(output, new byte[bufferSize]);
        writer.Write(0, 1, 1);
        writer.Restart(0);
        writer.Write(0, 0, 1);
        writer.Finish();
        ReadOnlySpan<byte> expected = [0xFF, 0x00, 0xFF, 0xD0, 0x7F];
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks against a bit-at-a-time reference across varied stuffing and padding positions.</summary>
    /// <param name="cancellationToken">Cancels between generated streams.</param>
    [Test]
    public void Write_GeneratedFields_MatchesBitwiseReference(CancellationToken cancellationToken)
    {
        var fields = Gen.Select(Gen.UInt, Gen.Int[0, MaximumWidth], static (value, width) => new Field(value, width));
        fields.Array[FieldsPerCase].Sample(input => MatchesReference(input, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Writes the low bits of each field through the production code and magnitude path.</summary>
    /// <param name="fields">The generated fields to combine.</param>
    /// <param name="bufferSize">The pending byte capacity.</param>
    /// <returns>The encoded bytes.</returns>
    private static ArrayBufferWriter<byte> WriteFields(ReadOnlySpan<Field> fields, int bufferSize)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new JpegEntropyWriter<IBufferWriter<byte>>(output, new byte[bufferSize]);
        foreach (var (value, width) in fields)
        {
            var magnitudeWidth = Math.Min(MaximumCode, width);
            var codeWidth = width - magnitudeWidth;
            var code = (value >> magnitudeWidth) & ((1U << codeWidth) - 1);
            writer.Write((code << JpegEncoderTables.LengthBits) | (uint)codeWidth, value & ((1U << magnitudeWidth) - 1), magnitudeWidth);
        }

        writer.Finish();
        return output;
    }

    /// <summary>Constructs reference bytes one bit at a time, then applies the marker escape rule.</summary>
    /// <param name="fields">The generated fields to combine.</param>
    /// <param name="cancellationToken">Cancels checking.</param>
    /// <returns>Whether the encoder produces exactly the reference bytes.</returns>
    private static bool MatchesReference(ReadOnlySpan<Field> fields, CancellationToken cancellationToken)
    {
        const int ReferenceBufferSize = 23;
        cancellationToken.ThrowIfCancellationRequested();
        var bits = new List<uint>();
        foreach (var (value, width) in fields)
        {
            for (var shift = width - 1; shift >= 0; shift--)
            {
                bits.Add((value >> shift) & 1);
            }
        }

        while (bits.Count % ByteBits != 0)
        {
            bits.Add(1);
        }

        var actual = WriteFields(fields, ReferenceBufferSize);
        return actual.WrittenSpan.SequenceEqual(PackReference(bits));
    }

    /// <summary>Packs the individual bits and inserts zero after each marker byte.</summary>
    /// <param name="bits">The padded bits in stream order.</param>
    /// <returns>The expected stuffed scan bytes.</returns>
    private static byte[] PackReference(List<uint> bits)
    {
        var bytes = new List<byte>();
        for (var offset = 0; offset < bits.Count; offset += ByteBits)
        {
            var value = 0U;
            for (var index = 0; index < ByteBits; index++)
            {
                value = (value << 1) | bits[offset + index];
            }

            bytes.Add((byte)value);
            if (value == byte.MaxValue)
            {
                bytes.Add(0);
            }
        }

        return [.. bytes];
    }

    /// <summary>Stores one field of right-aligned bits.</summary>
    /// <param name="Value">The bits, with high unused bits ignored.</param>
    /// <param name="Width">The number of low bits to write.</param>
    private readonly record struct Field(uint Value, int Width);
}
