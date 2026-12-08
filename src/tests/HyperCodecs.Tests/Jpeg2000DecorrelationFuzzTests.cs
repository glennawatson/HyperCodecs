// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks generated Annex J array transforms against T.801 equation J-2 and damaged transform markers.</summary>
public sealed class Jpeg2000DecorrelationFuzzTests
{
    /// <summary>The number of coded components feeding the matrix.</summary>
    private const int CodedComponents = 2;

    /// <summary>The number of reconstructed components written by the matrix.</summary>
    private const int OutputComponents = 3;

    /// <summary>The MCT marker code.</summary>
    private const ushort ArrayMarker = 0xFF74;

    /// <summary>The MCC marker code.</summary>
    private const ushort CollectionMarker = 0xFF75;

    /// <summary>The CBD descriptor for unsigned 8-bit reconstructed samples.</summary>
    private const byte UnsignedByte = 0x07;

    /// <summary>The largest reconstructed unsigned 8-bit sample.</summary>
    private const int MaximumSample = byte.MaxValue;

    /// <summary>The fixed CsCheck seed so failures reproduce.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The widest generated image.</summary>
    private const int MaximumWidth = 12;

    /// <summary>The tallest generated image.</summary>
    private const int MaximumHeight = 6;

    /// <summary>The largest generated matrix coefficient magnitude.</summary>
    private const int MaximumWeight = 3;

    /// <summary>The largest generated offset magnitude.</summary>
    private const int MaximumOffset = 400;

    /// <summary>Gets generated images, integer matrices and offsets.</summary>
    private static Gen<MatrixCase> Cases { get; } = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
        .SelectMany(static size => Gen.Select(
            Gen.Int[sbyte.MinValue, sbyte.MaxValue].Array[size.Width * size.Height * CodedComponents],
            Gen.Int[-MaximumWeight, MaximumWeight].Array[CodedComponents * OutputComponents],
            Gen.Int[-MaximumOffset, MaximumOffset].Array[OutputComponents],
            (samples, matrix, offsets) => new MatrixCase(size, samples, matrix, offsets)));

    /// <summary>Checks that every generated integer transform reproduces the clipped J-2 result exactly.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when the sampled images agree.</returns>
    [Test]
    public async Task DecodePlanar_GeneratedIntegerMatrix_MatchesEquationJ2(CancellationToken token)
    {
        const int Trials = 64;
        var checkedCases = 0;
        Cases.Sample(
            sample =>
            {
                checkedCases++;
                return DecodesExactly(sample, token);
            },
            seed: Seed,
            iter: Trials,
            threads: 1);
        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Trials);
    }

    /// <summary>Checks that damaged CBD, MCO, MCC and MCT bytes are rejected or decoded within the destination.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task that completes after the generated mutations.</returns>
    [Test]
    public async Task DecodePlanar_MutatedTransformMarkers_StaysWithinDestination(CancellationToken token)
    {
        const int Trials = 400;
        const int Width = 5;
        const int Height = 3;
        const int Stride = 37;
        var size = new ImageSize(Width, Height);
        int[] samples = [.. Enumerable.Range(0, size.Width * size.Height * CodedComponents).Select(static value => (sbyte)(value * Stride))];
        int[] matrix = [1, -2, 0, 3, 2, 1];
        int[] offsets = [12, 128, -60];
        var markers = WriteMarkers(matrix, offsets);
        var source = Jpeg2000DecorrelationInput.AddMain(Jpeg2000DecorrelationInput.EncodeSigned(samples, size, size, CodedComponents, token), markers, false);
        var start = SizeEnd(source);
        var output = new int[(size.Width * size.Height * OutputComponents) + 1];
        var checkedCases = 0;
        Gen.Select(Gen.Int[start, start + markers.Length - 1], Gen.Byte[1, byte.MaxValue], static (offset, mask) => new Mutation(offset, mask))
            .Sample(
                mutation =>
                {
                    checkedCases++;
                    return StaysBounded(source, mutation, output, token);
                },
                seed: Seed,
                iter: Trials,
                threads: 1);
        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Trials);
    }

    /// <summary>Encodes, wraps and decodes one generated case and compares it with the equation.</summary>
    /// <param name="sample">The generated case.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether every reconstructed sample matched.</returns>
    private static bool DecodesExactly(MatrixCase sample, CancellationToken token)
    {
        var (size, samples, matrix, offsets) = sample;
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(samples, size, size, CodedComponents, token);
        var source = Jpeg2000DecorrelationInput.AddMain(raw, WriteMarkers(matrix, offsets), false);
        var decoded = new int[size.Width * size.Height * OutputComponents];
        _ = Jpeg2000Decoder.DecodePlanar(source, decoded, token);
        return decoded.AsSpan().SequenceEqual(Expected(sample));
    }

    /// <summary>Computes J-2 for the permuted collection, then clips to the unsigned CBD range.</summary>
    /// <param name="sample">The generated case.</param>
    /// <returns>The expected planar output.</returns>
    private static int[] Expected(MatrixCase sample)
    {
        var (size, samples, matrix, offsets) = sample;
        var area = size.Width * size.Height;
        ReadOnlySpan<int> inputs = [1, 0];
        ReadOnlySpan<int> outputs = [2, 0, 1];
        var result = new int[area * OutputComponents];
        for (var row = 0; row < OutputComponents; row++)
        {
            for (var pixel = 0; pixel < area; pixel++)
            {
                var value = offsets[row];
                for (var column = 0; column < CodedComponents; column++)
                {
                    value += matrix[(row * CodedComponents) + column] * samples[(inputs[column] * area) + pixel];
                }

                result[(outputs[row] * area) + pixel] = Math.Clamp(value, 0, MaximumSample);
            }
        }

        return result;
    }

    /// <summary>Applies one mutation and decodes into a guarded destination.</summary>
    /// <param name="source">The valid codestream.</param>
    /// <param name="mutation">The changed byte and mask.</param>
    /// <param name="output">The reusable output with one guard sample.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the guard survived, whether or not the input was rejected.</returns>
    private static bool StaysBounded(byte[] source, Mutation mutation, int[] output, CancellationToken token)
    {
        const int Guard = 0x5A5A5A5A;
        var damaged = (byte[])source.Clone();
        damaged[mutation.Offset] ^= mutation.Mask;
        output[^1] = Guard;
        try
        {
            _ = Jpeg2000Decoder.DecodePlanar(damaged, output.AsSpan(0, output.Length - 1), token);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
        {
        }

        return output[^1] == Guard;
    }

    /// <summary>Writes CBD, MCO, the offset and matrix arrays as 16-bit integers, and the permuted collection.</summary>
    /// <param name="matrix">The row-major 3 by 2 matrix.</param>
    /// <param name="offsets">The three output offsets.</param>
    /// <returns>The marker bytes to place after SIZ.</returns>
    private static byte[] WriteMarkers(ReadOnlySpan<int> matrix, ReadOnlySpan<int> offsets)
    {
        const byte MatrixKind = 0x01;
        const byte OffsetKind = 0x02;
        const byte MatrixIndex = 0x01;
        const byte OffsetIndex = 0x02;
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(writer, OutputComponents, UnsignedByte);
        Jpeg2000DecorrelationInput.Write(writer, ArrayMarker, WriteArray(OffsetKind, OffsetIndex, offsets));
        Jpeg2000DecorrelationInput.Write(writer, ArrayMarker, WriteArray(MatrixKind, MatrixIndex, matrix));
        Jpeg2000DecorrelationInput.Write(writer, CollectionMarker, [0, 0, 0, 0, 0, .. Jpeg2000DecorrelationInput.RectangularCollection]);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Serializes one unfragmented MCT payload of 16-bit signed elements.</summary>
    /// <param name="kind">The array kind in the high Imct byte.</param>
    /// <param name="index">The array index.</param>
    /// <param name="values">The elements.</param>
    /// <returns>The marker payload.</returns>
    private static byte[] WriteArray(byte kind, byte index, ReadOnlySpan<int> values)
    {
        const int Prefix = sizeof(ushort) * 3;
        var payload = new byte[Prefix + (values.Length * sizeof(short))];
        payload[sizeof(ushort)] = kind;
        payload[sizeof(ushort) + 1] = index;
        for (var element = 0; element < values.Length; element++)
        {
            BinaryPrimitives.WriteInt16BigEndian(payload.AsSpan(Prefix + (element * sizeof(short))), (short)values[element]);
        }

        return payload;
    }

    /// <summary>Finds the first byte after SIZ, where the test markers start.</summary>
    /// <param name="source">The wrapped codestream.</param>
    /// <returns>The offset of the first transform marker.</returns>
    private static int SizeEnd(ReadOnlySpan<byte> source)
    {
        const int LengthOffset = sizeof(ushort) * 2;
        return LengthOffset + BinaryPrimitives.ReadUInt16BigEndian(source[LengthOffset..]);
    }

    /// <summary>A single XOR mutation.</summary>
    /// <param name="Offset">The mutated byte.</param>
    /// <param name="Mask">The bits to flip.</param>
    private readonly record struct Mutation(int Offset, byte Mask);

    /// <summary>One generated image and integer transform.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Samples">The coded signed samples in planar order.</param>
    /// <param name="Matrix">The row-major 3 by 2 matrix.</param>
    /// <param name="Offsets">The output offsets.</param>
    private sealed record MatrixCase(ImageSize Size, int[] Samples, int[] Matrix, int[] Offsets);
}
