// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Dng;

/// <summary>Stores whole sensor words little-endian and packed samples most significant bit first.</summary>
internal static class DngRawPacking
{
    /// <summary>The number of samples encoded per writer request, a multiple of eight.</summary>
    private const int ChunkSamples = 4_096;

    /// <summary>Appends the exact declared samples including any necessary row-end padding.</summary>
    /// <param name="samples">The validated unsigned sample values.</param>
    /// <param name="strips">The number of samples in each stored row.</param>
    /// <param name="bits">The stored bits per sample.</param>
    /// <param name="destination">The writer at the first raw strip.</param>
    /// <param name="cancellationToken">Cancels between bounded writes.</param>
    internal static void Write(ReadOnlySpan<ushort> samples, DngWriteStrips strips, int bits, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        if (bits is DngRaw.ByteBits or DngRawWriter.WordBits)
        {
            WriteAligned(samples, bits, destination, cancellationToken);
            return;
        }

        while (!samples.IsEmpty)
        {
            WritePackedRow(samples[..strips.RowSamples], bits, destination, cancellationToken);
            samples = samples[strips.RowSamples..];
        }
    }

    /// <summary>Writes contiguous whole-byte samples in bounded chunks.</summary>
    /// <param name="samples">Raw codes with byte-aligned precision.</param>
    /// <param name="bits">Eight or sixteen bits per sample.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels between output chunks.</param>
    private static void WriteAligned(ReadOnlySpan<ushort> samples, int bits, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var sampleBytes = bits / DngRaw.ByteBits;
        while (!samples.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(samples.Length, ChunkSamples);
            var length = count * sampleBytes;
            var output = destination.GetSpan(length)[..length];
            if (sampleBytes == 1)
            {
                Narrow(samples[..count], output);
            }
            else
            {
                WriteWords(samples[..count], output);
            }

            destination.Advance(length);
            samples = samples[count..];
        }
    }

    /// <summary>Converts validated byte-precision samples to bytes without truncating any sensor bits.</summary>
    /// <param name="samples">The values, all in the range from 0 through 255.</param>
    /// <param name="output">One output byte per sample.</param>
    private static void Narrow(ReadOnlySpan<ushort> samples, Span<byte> output)
    {
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var end = samples.Length - Vector<byte>.Count;
            for (; index <= end; index += Vector<byte>.Count)
            {
                var first = new Vector<ushort>(samples[index..]);
                Vector.Narrow(first, new(samples[(index + Vector<ushort>.Count)..])).CopyTo(output[index..]);
            }
        }

        for (; index < samples.Length; index++)
        {
            output[index] = (byte)samples[index];
        }
    }

    /// <summary>Writes 16-bit sensor codes in the TIFF file byte order.</summary>
    /// <param name="samples">The complete 16-bit values.</param>
    /// <param name="output">The little-endian output bytes.</param>
    private static void WriteWords(ReadOnlySpan<ushort> samples, Span<byte> output)
    {
        if (BitConverter.IsLittleEndian)
        {
            MemoryMarshal.AsBytes(samples).CopyTo(output);
            return;
        }

        for (var index = 0; index < samples.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(output[(index * sizeof(ushort))..], samples[index]);
        }
    }

    /// <summary>Packs one row, padding its last byte rather than continuing into the next row.</summary>
    /// <param name="samples">Exactly the samples belonging to one row.</param>
    /// <param name="bits">The precision of each packed sample.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels between chunks within the row.</param>
    private static void WritePackedRow(ReadOnlySpan<ushort> samples, int bits, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!samples.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(samples.Length, ChunkSamples);
            var length = ((count * bits) + DngRaw.ByteBits - 1) / DngRaw.ByteBits;
            Pack(samples[..count], bits, destination.GetSpan(length));
            destination.Advance(length);
            samples = samples[count..];
        }
    }

    /// <summary>Packs contiguous codes into an MSB-first byte sequence and clears unused final bits.</summary>
    /// <param name="samples">The sensor samples to pack.</param>
    /// <param name="bits">The number of bits to emit for each value.</param>
    /// <param name="output">The next bytes in the uncompressed strip.</param>
    private static void Pack(ReadOnlySpan<ushort> samples, int bits, Span<byte> output)
    {
        var pending = 0U;
        var pendingBits = 0;
        var position = 0;
        foreach (var sample in samples)
        {
            pending = (pending << bits) | sample;
            pendingBits += bits;
            while (pendingBits >= DngRaw.ByteBits)
            {
                pendingBits -= DngRaw.ByteBits;
                output[position] = (byte)(pending >> pendingBits);
                position++;
            }
        }

        if (pendingBits != 0)
        {
            output[position] = (byte)(pending << (DngRaw.ByteBits - pendingBits));
        }
    }
}
