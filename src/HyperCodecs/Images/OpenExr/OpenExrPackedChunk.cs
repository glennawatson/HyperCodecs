// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.OpenExr;

/// <summary>Expands losslessly compressed OpenEXR chunks.</summary>
internal static class OpenExrPackedChunk
{
    /// <summary>The bias applied to each byte difference before compression.</summary>
    private const int PredictorBias = 128;

    /// <summary>The number of bytes in each interleaved pair.</summary>
    private const int PairSize = 2;

    /// <summary>Gets the one-byte predictor prefix shift.</summary>
    private static ReadOnlySpan<byte> PrefixOne => [0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E];

    /// <summary>Gets the two-byte predictor prefix shift.</summary>
    private static ReadOnlySpan<byte> PrefixTwo => [0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D];

    /// <summary>Gets the four-byte predictor prefix shift.</summary>
    private static ReadOnlySpan<byte> PrefixFour => [0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B];

    /// <summary>Gets the eight-byte predictor prefix shift.</summary>
    private static ReadOnlySpan<byte> PrefixEight => [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07];

    /// <summary>Expands a compressed chunk, reverses byte prediction and interleaves the byte streams.</summary>
    /// <param name="packed">The compressed payload.</param>
    /// <param name="method">The declared compression method.</param>
    /// <param name="transformed">Temporary space for the rearranged scanline bytes.</param>
    /// <param name="output">The full expanded chunk.</param>
    /// <param name="zlib">The optional inflater reused across chunks.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    internal static void Expand(
        ReadOnlyMemory<byte> packed,
        OpenExrCompression method,
        Span<byte> transformed,
        Span<byte> output,
        ref BoundedZlibSession? zlib,
        CancellationToken cancellationToken)
    {
        if (method == OpenExrCompression.RunLength)
        {
            UnpackRuns(packed.Span, transformed, cancellationToken);
        }
        else
        {
            zlib ??= new BoundedZlibSession(true);
            BoundedZlibSession.DecodeFramework(zlib.Value, packed, transformed, cancellationToken);
        }

        RestoreBytes(transformed, output, cancellationToken);
    }

    /// <summary>Expands signed OpenEXR run-length runs to the complete predicted byte stream.</summary>
    /// <param name="input">The encoded runs.</param>
    /// <param name="output">The exact expanded length.</param>
    /// <param name="cancellationToken">Cancels expansion between runs.</param>
    /// <exception cref="InvalidDataException">A run reads or writes past the end, or the output is short.</exception>
    private static void UnpackRuns(ReadOnlySpan<byte> input, Span<byte> output, CancellationToken cancellationToken)
    {
        while (!input.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var control = (sbyte)input[0];
            input = input[1..];
            var length = control < 0 ? -control : control + 1;
            var inputLength = control < 0 ? length : 1;
            if (inputLength > input.Length || length > output.Length)
            {
                throw new InvalidDataException("Invalid OpenEXR RLE run length.");
            }

            if (control < 0)
            {
                input[..length].CopyTo(output);
            }
            else
            {
                output[..length].Fill(input[0]);
            }

            input = input[inputLength..];
            output = output[length..];
        }

        if (!output.IsEmpty)
        {
            throw new InvalidDataException("Truncated OpenEXR RLE pixel data.");
        }
    }

    /// <summary>Reverses the biased predictor and restores alternating even and odd bytes.</summary>
    /// <param name="transformed">The predicted bytes, with all even positions first.</param>
    /// <param name="output">The original consecutive pixel bytes.</param>
    /// <param name="cancellationToken">Cancels work before each restoration pass.</param>
    private static void RestoreBytes(Span<byte> transformed, Span<byte> output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReversePrediction(transformed);

        cancellationToken.ThrowIfCancellationRequested();
        var second = (transformed.Length + 1) / PairSize;
        var even = transformed[..second];
        var odd = transformed[second..];
        var firstScalar = Vector128.IsHardwareAccelerated ? InterleaveVectors(even, odd, output) : 0;
        for (var index = firstScalar; index < odd.Length; index++)
        {
            output[index * PairSize] = even[index];
            output[(index * PairSize) + 1] = odd[index];
        }

        if (even.Length != odd.Length)
        {
            output[^1] = even[^1];
        }
    }

    /// <summary>Reconstructs the biased byte differences with inclusive modulo-256 vector sums.</summary>
    /// <param name="samples">The complete predicted chunk, including its literal first byte.</param>
    private static void ReversePrediction(Span<byte> samples)
    {
        var previous = samples[0];
        var index = 1;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var start = ref MemoryMarshal.GetReference(samples);
            var bias = Vector128.Create((byte)PredictorBias);
            for (; index <= samples.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var delta = Vector128.LoadUnsafe(ref start, (nuint)index) - bias;
                delta += Vector128.Shuffle(delta, Vector128.Create(PrefixOne));
                delta += Vector128.Shuffle(delta, Vector128.Create(PrefixTwo));
                delta += Vector128.Shuffle(delta, Vector128.Create(PrefixFour));
                delta += Vector128.Shuffle(delta, Vector128.Create(PrefixEight));
                var restored = delta + Vector128.Create(previous);
                previous = restored.GetElement(Vector128<byte>.Count - 1);
                restored.StoreUnsafe(ref start, (nuint)index);
            }
        }

        for (; index < samples.Length; index++)
        {
            previous = (byte)(previous + samples[index] - PredictorBias);
            samples[index] = previous;
        }
    }

    /// <summary>Interleaves complete vector blocks from the two byte planes.</summary>
    /// <param name="even">The bytes at even output positions.</param>
    /// <param name="odd">The bytes at odd output positions.</param>
    /// <param name="output">The reconstructed pixel bytes.</param>
    /// <returns>The first byte position in each plane that still needs scalar processing.</returns>
    private static int InterleaveVectors(ReadOnlySpan<byte> even, ReadOnlySpan<byte> odd, Span<byte> output)
    {
        ref var evenStart = ref MemoryMarshal.GetReference(even);
        ref var oddStart = ref MemoryMarshal.GetReference(odd);
        ref var destination = ref MemoryMarshal.GetReference(output);
        var index = 0;
        for (; index <= odd.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var left = Vector128.LoadUnsafe(ref evenStart, (nuint)index);
            var right = Vector128.LoadUnsafe(ref oddStart, (nuint)index);
            VectorZip.LowerBytes(left, right).StoreUnsafe(ref destination, (nuint)(index * PairSize));
            VectorZip.UpperBytes(left, right).StoreUnsafe(ref destination, (nuint)((index * PairSize) + Vector128<byte>.Count));
        }

        return index;
    }
}
