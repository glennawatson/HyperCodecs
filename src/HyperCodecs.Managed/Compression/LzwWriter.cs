// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression;

/// <summary>Encodes the shared TIFF and PDF LZW stream without a sample predictor.</summary>
internal static class LzwWriter
{
    /// <summary>The number of input bytes between cancellation checks.</summary>
    private const int BatchBytes = 4096;

    /// <summary>Writes or sizes a complete LZW stream.</summary>
    /// <param name="source">The bytes to compress.</param>
    /// <param name="destination">The output span, or an empty span for sizing only.</param>
    /// <param name="earlyChange">The number of entries by which to advance code widening.</param>
    /// <param name="clearAt">The first dictionary entry not used before clearing.</param>
    /// <param name="cancellationToken">Cancels between bounded batches.</param>
    /// <returns>The byte-aligned stream length.</returns>
    [SkipLocalsInit]
    internal static int Encode(ReadOnlySpan<byte> source, Span<byte> destination, int earlyChange, int clearAt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<uint> lookup = stackalloc uint[LzwWriteDictionary.HashCapacity];
        var dictionary = new LzwWriteDictionary(lookup, destination, earlyChange, clearAt);
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(BatchBytes, source.Length);
            dictionary.Append(source[..count]);
            source = source[count..];
        }

        return dictionary.Finish();
    }

    /// <summary>Writes a PDF code stream directly to bounded reservations in a buffer writer.</summary>
    /// <typeparam name="TWriter">The encoded payload writer.</typeparam>
    /// <param name="source">The bytes to compress.</param>
    /// <param name="destination">The output writer, which must not borrow the input storage.</param>
    /// <param name="earlyChange">The number of entries by which to advance code widening.</param>
    /// <param name="cancellationToken">Cancels between bounded batches.</param>
    [SkipLocalsInit]
    internal static void EncodeTo<TWriter>(
        scoped ReadOnlySpan<byte> source,
        scoped ref TWriter destination,
        int earlyChange,
        CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<uint> lookup = stackalloc uint[LzwWriteDictionary.HashCapacity];
        byte[]? scratch = null;
        try
        {
            var output = Reserve(ref destination, ref scratch, Math.Min(BatchBytes, source.Length));
            var dictionary = new LzwWriteDictionary(lookup, output, earlyChange, LzwCode.TableSize);
            while (source.Length > BatchBytes)
            {
                dictionary.Append(source[..BatchBytes]);
                Commit(ref destination, output[..dictionary.BytesWritten], scratch);
                cancellationToken.ThrowIfCancellationRequested();
                source = source[BatchBytes..];
                output = Reserve(ref destination, ref scratch, Math.Min(BatchBytes, source.Length));
                dictionary.ContinueIn(output);
            }

            if (!source.IsEmpty)
            {
                dictionary.Append(source);
            }

            Commit(ref destination, output[..dictionary.Finish()], scratch);
        }
        finally
        {
            if (scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }
        }
    }

    /// <summary>Borrows a direct output span if the writer can fit the batch without a growth request.</summary>
    /// <typeparam name="TWriter">The encoded payload writer.</typeparam>
    /// <param name="destination">The output writer.</param>
    /// <param name="scratch">The lazily rented fallback buffer for writers with less space.</param>
    /// <param name="count">The number of source bytes in the batch.</param>
    /// <returns>The span for the next batch.</returns>
    private static Span<byte> Reserve<TWriter>(scoped ref TWriter destination, ref byte[]? scratch, int count)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        // A bounded writer may have room for the actual output but not its upper bound.
        var output = destination.GetSpan(1);
        return output.Length >= BatchCapacity(count) ? output : scratch ??= ArrayPool<byte>.Shared.Rent(BatchCapacity(BatchBytes));
    }

    /// <summary>Commits the completed code bytes and copies them only when they were staged.</summary>
    /// <typeparam name="TWriter">The encoded payload writer.</typeparam>
    /// <param name="destination">The output writer.</param>
    /// <param name="encoded">The newly encoded bytes.</param>
    /// <param name="scratch">The fallback span for writers with less space.</param>
    private static void Commit<TWriter>(scoped ref TWriter destination, scoped ReadOnlySpan<byte> encoded, scoped ReadOnlySpan<byte> scratch)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        if (encoded.Overlaps(scratch))
        {
            encoded.CopyTo(destination.GetSpan(encoded.Length));
        }

        destination.Advance(encoded.Length);
    }

    /// <summary>Bounds a batch, including pending bits, the final data code and control codes.</summary>
    /// <param name="count">The number of source bytes in the batch.</param>
    /// <returns>The minimum safe reservation.</returns>
    private static int BatchCapacity(int count)
    {
        // 4,096 input bytes can clear a 3,838-entry dictionary at most twice.
        const int ExtraOutputBytes = 12;
        return (((count * LzwCode.MaximumWidth) + LzwCode.ByteBits - 1) / LzwCode.ByteBits) + ExtraOutputBytes;
    }
}
