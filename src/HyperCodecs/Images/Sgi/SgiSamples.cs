// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Sgi;

/// <summary>Writes one SGI channel to its position in packed RGBA pixels.</summary>
internal static class SgiSamples
{
    /// <summary>The low seven bits hold the run count.</summary>
    private const int CountMask = 0x7F;

    /// <summary>Bit seven selects a literal rather than repeated samples.</summary>
    private const int LiteralFlag = 0x80;

    /// <summary>Places four contiguous samples in one channel of four packed pixels.</summary>
    private static readonly Vector128<byte> ScatterIndices =
        Vector128.Create((byte)0x00, 0xFF, 0xFF, 0xFF, 0x01, 0xFF, 0xFF, 0xFF, 0x02, 0xFF, 0xFF, 0xFF, 0x03, 0xFF, 0xFF, 0xFF);

    /// <summary>Selects only the output bytes touched by the channel shuffle.</summary>
    private static readonly Vector128<byte> ScatterMask = Vector128.Shuffle(Vector128<byte>.AllBitsSet, ScatterIndices);

    /// <summary>Scatters a verbatim row or literal run into a single output channel.</summary>
    /// <param name="source">The complete source samples.</param>
    /// <param name="destination">The output starting at the channel's first sample.</param>
    /// <param name="sampleBytes">The encoded sample width.</param>
    internal static void Copy(ReadOnlySpan<byte> source, Span<byte> destination, int sampleBytes)
    {
        if (sampleBytes == 1)
        {
            CopyBytes(source, destination);
            return;
        }

        var position = 0;
        for (var offset = 0; offset < source.Length; offset += sizeof(ushort))
        {
            destination[position] = ReadSample(source[offset..], sizeof(ushort));
            position += ImageSize.PixelBytes;
        }
    }

    /// <summary>Expands a run-length row into one channel and checks its exact decoded length.</summary>
    /// <param name="source">The encoded bytes declared for this row.</param>
    /// <param name="destination">The output starting at the channel's first sample.</param>
    /// <param name="width">The number of samples in the output row.</param>
    /// <param name="sampleBytes">The width of both samples and run headers.</param>
    /// <param name="cancellationToken">Cancels run expansion.</param>
    /// <exception cref="InvalidDataException">The runs do not match the encoded or decoded row bounds.</exception>
    internal static void Expand(ReadOnlySpan<byte> source, Span<byte> destination, int width, int sampleBytes, CancellationToken cancellationToken)
    {
        var written = 0;
        while (source.Length >= sampleBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = source[sampleBytes - 1];
            var count = command & CountMask;
            source = source[sampleBytes..];
            if (count == 0)
            {
                break;
            }

            var literal = (command & LiteralFlag) != 0;
            var runBytes = (literal ? count : 1) * sampleBytes;
            if (count > width - written || runBytes > source.Length)
            {
                throw new InvalidDataException("An SGI run exceeds its encoded or decoded row.");
            }

            WriteRun(source[..runBytes], destination[(written * ImageSize.PixelBytes)..], sampleBytes, count, literal);
            source = source[runBytes..];
            written += count;
        }

        // FFmpeg ends a row at its declared byte boundary without writing a zero command.
        if (written != width || !source.IsEmpty)
        {
            throw new InvalidDataException("The SGI runs do not match the row length.");
        }
    }

    /// <summary>Scatters eight-bit samples without overwriting the other channels.</summary>
    /// <param name="source">The contiguous samples.</param>
    /// <param name="destination">The output beginning at this channel's first byte.</param>
    private static void CopyBytes(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            while (source.Length >= sizeof(uint) && destination.Length >= Vector128<byte>.Count)
            {
                var samples = Vector128.CreateScalarUnsafe(MemoryMarshal.Read<uint>(source)).AsByte();
                var channels = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(destination));
                var pixels = Vector128.ConditionalSelect(ScatterMask, Vector128.Shuffle(samples, ScatterIndices), channels);
                pixels.StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[sizeof(uint)..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        var position = 0;
        foreach (var sample in source)
        {
            destination[position] = sample;
            position += ImageSize.PixelBytes;
        }
    }

    /// <summary>Writes one run into the destination channel.</summary>
    /// <param name="source">The encoded run samples.</param>
    /// <param name="destination">The output starting at the first sample of the run.</param>
    /// <param name="sampleBytes">The encoded sample width.</param>
    /// <param name="count">The number of samples the run writes.</param>
    /// <param name="literal">Whether each output sample has a separate source value.</param>
    private static void WriteRun(ReadOnlySpan<byte> source, Span<byte> destination, int sampleBytes, int count, bool literal)
    {
        if (literal)
        {
            Copy(source, destination, sampleBytes);
            return;
        }

        var sample = ReadSample(source, sampleBytes);
        Fill(destination, count, sample);
    }

    /// <summary>Writes a repeated sample without altering the other channels.</summary>
    /// <param name="destination">The output starting at the first sample of the run.</param>
    /// <param name="count">The number of samples in the run.</param>
    /// <param name="sample">The repeated channel value.</param>
    private static void Fill(Span<byte> destination, int count, byte sample)
    {
        if (Vector128.IsHardwareAccelerated && count >= Vector128<uint>.Count)
        {
            var repeated = Vector128.Create(sample);
            while (count >= Vector128<uint>.Count && destination.Length >= Vector128<byte>.Count)
            {
                var channels = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(destination));
                var pixels = Vector128.ConditionalSelect(ScatterMask, repeated, channels);
                pixels.StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                destination = destination[Vector128<byte>.Count..];
                count -= Vector128<uint>.Count;
            }
        }

        var end = count * ImageSize.PixelBytes;
        for (var position = 0; position < end; position += ImageSize.PixelBytes)
        {
            destination[position] = sample;
        }
    }

    /// <summary>Normalizes a big-endian sample to eight bits.</summary>
    /// <param name="source">The encoded sample.</param>
    /// <param name="sampleBytes">The encoded sample width.</param>
    /// <returns>The rounded eight-bit channel value.</returns>
    private static byte ReadSample(ReadOnlySpan<byte> source, int sampleBytes) =>
        sampleBytes == 1 ? source[0] : (byte)(((BinaryPrimitives.ReadUInt16BigEndian(source) * byte.MaxValue) + (ushort.MaxValue >> 1)) / ushort.MaxValue);
}
