// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images;

/// <summary>Handles PDF TIFF prediction, including packed components and big-endian words.</summary>
internal static class PdfTiffPrediction
{
    /// <summary>Gets the byte selector that swaps each word on little-endian machines and keeps it on big-endian machines.</summary>
    private static readonly Vector128<byte> NativeOrder = Vector128.Create((ushort)0x0001, 0x0203, 0x0405, 0x0607, 0x0809, 0x0A0B, 0x0C0D, 0x0E0F).AsByte();

    /// <summary>Writes each row's unsigned modular differences.</summary>
    /// <param name="samples">The original rows.</param>
    /// <param name="destination">Receives the rows of differences.</param>
    /// <param name="layout">The validated row sizes.</param>
    /// <param name="options">The component count and bit depth.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Encode(ReadOnlySpan<byte> samples, Span<byte> destination, PdfPredictorLayout layout, PdfPredictorOptions options, CancellationToken cancellationToken)
    {
        for (var start = 0; start < samples.Length; start += layout.RowBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = samples.Slice(start, layout.RowBytes);
            var target = destination.Slice(start, layout.RowBytes);
            WriteRow(row, target, layout, options, cancellationToken);
        }
    }

    /// <summary>Restores independent rows of TIFF differences.</summary>
    /// <param name="data">The encoded rows, overwritten with original samples.</param>
    /// <param name="layout">The validated row sizes.</param>
    /// <param name="options">The component count and bit depth.</param>
    /// <param name="tailBytes">The number of bytes in the incomplete final row.</param>
    /// <param name="includePackedPadding">Whether unused packed bits are also predicted samples.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The number of restored bytes.</returns>
    internal static int Decode(Span<byte> data, PdfPredictorLayout layout, PdfPredictorOptions options, int tailBytes, bool includePackedPadding, CancellationToken cancellationToken)
    {
        var completeBytes = data.Length - tailBytes;
        var samplesPerRow = includePackedPadding ? (long)layout.RowBytes * PdfPredictorLayout.ByteBits / options.BitsPerComponent : layout.SampleCount;
        for (var start = 0; start < completeBytes; start += layout.RowBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReverseRow(data.Slice(start, layout.RowBytes), samplesPerRow, options, cancellationToken);
        }

        if (tailBytes != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var samples = (long)tailBytes * PdfPredictorLayout.ByteBits / options.BitsPerComponent;
            ReverseRow(data[completeBytes..], samples, options, cancellationToken);
        }

        return data.Length;
    }

    /// <summary>Reconstructs the available samples in one row.</summary>
    /// <param name="row">The encoded row or its available prefix.</param>
    /// <param name="samples">The number of complete samples to decode.</param>
    /// <param name="options">The component count and bit depth.</param>
    /// <param name="cancellationToken">Cancels between portions of a wide row.</param>
    private static void ReverseRow(Span<byte> row, long samples, PdfPredictorOptions options, CancellationToken cancellationToken)
    {
        switch (options.BitsPerComponent)
        {
            case PdfPredictorLayout.ByteBits:
            {
                ReverseBytes(row, options.Colors, cancellationToken);
                break;
            }

            case PdfPredictorLayout.WordBits:
            {
                ReverseWords(MemoryMarshal.Cast<byte, ushort>(row), options.Colors, cancellationToken);
                break;
            }

            default:
            {
                PdfPackedPrediction.Transform(row, row, samples, options, decode: true, cancellationToken);
                break;
            }
        }
    }

    /// <summary>Reconstructs byte differences with periodic checks even inside a wide row.</summary>
    /// <param name="row">The predicted samples in place.</param>
    /// <param name="stride">The number of samples per pixel.</param>
    /// <param name="cancellationToken">Cancels between row portions.</param>
    private static void ReverseBytes(Span<byte> row, int stride, CancellationToken cancellationToken)
    {
        var restored = stride;
        while (restored < row.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(PdfPredictorLayout.RecoveryChunkBytes, row.Length - restored);
            TiffPredictor.ReverseBytes(row.Slice(restored - stride, stride + count), stride);
            restored += count;
        }
    }

    /// <summary>Reconstructs word differences with periodic checks even inside a wide row.</summary>
    /// <param name="row">The big-endian samples in place.</param>
    /// <param name="stride">The number of samples per pixel.</param>
    /// <param name="cancellationToken">Cancels between row portions.</param>
    private static void ReverseWords(Span<ushort> row, int stride, CancellationToken cancellationToken)
    {
        const int ChunkWords = PdfPredictorLayout.RecoveryChunkBytes / sizeof(ushort);
        var restored = stride;
        while (restored < row.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(ChunkWords, row.Length - restored);
            TiffPredictor.ReverseShorts(row.Slice(restored - stride, stride + count), stride, littleEndian: false);
            restored += count;
        }
    }

    /// <summary>Writes one row, preserving its padding bits and initial components.</summary>
    /// <param name="row">The unpredicted row.</param>
    /// <param name="target">Receives the encoded bytes.</param>
    /// <param name="layout">The validated row sizes.</param>
    /// <param name="options">The component count and bit depth.</param>
    /// <param name="cancellationToken">Cancels packed sample prediction.</param>
    private static void WriteRow(ReadOnlySpan<byte> row, Span<byte> target, PdfPredictorLayout layout, PdfPredictorOptions options, CancellationToken cancellationToken)
    {
        row[..layout.PixelBytes].CopyTo(target);
        switch (options.BitsPerComponent)
        {
            case PdfPredictorLayout.ByteBits:
            {
                ImageByteDifference.Write(row[options.Colors..], row[..^options.Colors], target[options.Colors..], vectorize: true);
                break;
            }

            case PdfPredictorLayout.WordBits:
            {
                WriteWords(row, target, layout.PixelBytes);
                break;
            }

            default:
            {
                target[^1] = row[^1];
                PdfPackedPrediction.Transform(row, target, layout.SampleCount, options, decode: false, cancellationToken);
                break;
            }
        }
    }

    /// <summary>Subtracts big-endian words modulo 65536 without mixing byte lanes.</summary>
    /// <param name="row">The original components in wire order.</param>
    /// <param name="target">Receives the differences in wire order.</param>
    /// <param name="stride">The number of bytes per pixel.</param>
    private static void WriteWords(ReadOnlySpan<byte> row, Span<byte> target, int stride)
    {
        var index = stride;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var input = ref MemoryMarshal.GetReference(row);
            ref var output = ref MemoryMarshal.GetReference(target);
            for (; index <= row.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var current = NativeWords(Vector128.LoadUnsafe(ref input, (nuint)index).AsUInt16());
                var left = NativeWords(Vector128.LoadUnsafe(ref input, (nuint)(index - stride)).AsUInt16());
                NativeWords(current - left).AsByte().StoreUnsafe(ref output, (nuint)index);
            }
        }

        for (; index < row.Length; index += sizeof(ushort))
        {
            var current = BinaryPrimitives.ReadUInt16BigEndian(row[index..]);
            var left = BinaryPrimitives.ReadUInt16BigEndian(row[(index - stride)..]);
            BinaryPrimitives.WriteUInt16BigEndian(target[index..], unchecked((ushort)(current - left)));
        }
    }

    /// <summary>Converts words between big-endian and native order.</summary>
    /// <param name="words">The words to convert.</param>
    /// <returns>The words with the appropriate byte order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> NativeWords(Vector128<ushort> words) => Vector128.Shuffle(words.AsByte(), NativeOrder).AsUInt16();
}
