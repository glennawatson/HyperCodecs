// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
#if NET11_0_OR_GREATER
using System.Buffers;
using System.IO.Compression;
#else
using HyperCodecs.Compression;
#endif

namespace HyperCodecs.Compat;

/// <summary>Inflates independent gzip members into exact-size spans.</summary>
internal readonly record struct BoundedGzip : IDisposable
{
#if NET11_0_OR_GREATER
    /// <summary>The operation-owned inflater reused between members.</summary>
    private readonly GZipDecoder _decoder;

    /// <summary>Initializes a new instance of the <see cref="BoundedGzip"/> struct.</summary>
    /// <param name="decoder">The reusable inflater.</param>
    private BoundedGzip(GZipDecoder decoder) => _decoder = decoder;
#endif

    /// <inheritdoc />
#if NET11_0_OR_GREATER
    public void Dispose() => _decoder.Dispose();
#else
    public void Dispose()
    {
        // The managed fallback has no owned decoder state.
    }
#endif

    /// <summary>Creates the inflater for one image operation.</summary>
    /// <returns>The operation-owned inflater.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static BoundedGzip Open() =>
#if NET11_0_OR_GREATER
        new(new GZipDecoder());
#else
        default;
#endif

    /// <summary>Checks and inflates one complete gzip member.</summary>
    /// <param name="gzip">The operation's decoder.</param>
    /// <param name="source">The exact member bytes.</param>
    /// <param name="destination">The expected decoded bytes.</param>
    /// <param name="token">Cancels tile decoding.</param>
    /// <exception cref="InvalidDataException">The input is not one complete gzip member of the expected size.</exception>
    internal static void Decode(BoundedGzip gzip, ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
#if NET11_0_OR_GREATER
        gzip._decoder.Reset();
        var status = gzip._decoder.Decompress(source, destination, out var consumed, out var written);
        if (status == OperationStatus.DestinationTooSmall && written == destination.Length)
        {
            Span<byte> trailer = stackalloc byte[1];
            status = gzip._decoder.Decompress(source[consumed..], trailer, out var tail, out var excess);
            consumed += tail;
            written += excess;
        }

        if (status != OperationStatus.Done || written != destination.Length || consumed != source.Length)
        {
            throw new InvalidDataException("The gzip member or expanded tile length is invalid.");
        }
#else
        _ = gzip;
        GzipMember.Decode(source, destination, token);
#endif
        token.ThrowIfCancellationRequested();
    }
}
