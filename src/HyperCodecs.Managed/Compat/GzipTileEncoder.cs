// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.IO.Compression;
using System.Runtime.CompilerServices;
#if NET11_0_OR_GREATER
using System.Buffers;
#endif

namespace HyperCodecs.Compat;

/// <summary>Compresses independent gzip members into a caller-owned array.</summary>
internal readonly record struct GzipTileEncoder : IDisposable
{
    /// <summary>The compression level used for a gzip tile.</summary>
    private const int Fastest = 1;

#if NET11_0_OR_GREATER
    /// <summary>The encoder reused for every tile in one operation.</summary>
    private readonly GZipEncoder _encoder;

    /// <summary>Initializes a new instance of the <see cref="GzipTileEncoder"/> struct.</summary>
    /// <param name="encoder">The operation-owned compressor.</param>
    private GzipTileEncoder(GZipEncoder encoder) => _encoder = encoder;
#endif

    /// <inheritdoc />
#if NET11_0_OR_GREATER
    public void Dispose() => _encoder.Dispose();
#else
    public void Dispose()
    {
        // Each member's stream owns its compressor and is disposed before the method returns.
    }
#endif

    /// <summary>Creates the compressor for one image operation.</summary>
    /// <returns>The operation-owned compressor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static GzipTileEncoder Open() =>
#if NET11_0_OR_GREATER
        new(new GZipEncoder(Fastest));
#else
        default;
#endif

    /// <summary>Writes a complete gzip member into a pre-sized array segment.</summary>
    /// <param name="gzipEncoder">The operation's reusable compressor.</param>
    /// <param name="source">The tile's uncompressed bytes.</param>
    /// <param name="output">The contiguous compressed heap.</param>
    /// <param name="offset">The first free byte in the heap.</param>
    /// <param name="capacity">The amount of space available at the offset.</param>
    /// <returns>The size of the completed member.</returns>
    /// <exception cref="InvalidOperationException">The gzip encoder did not finish within the supplied bounds.</exception>
    internal static int Encode(GzipTileEncoder gzipEncoder, ReadOnlySpan<byte> source, byte[] output, int offset, int capacity)
    {
#if NET11_0_OR_GREATER
        gzipEncoder._encoder.Reset();
        var status = gzipEncoder._encoder.Compress(source, output.AsSpan(offset, capacity), out var consumed, out var written, isFinalBlock: true);
        return status == OperationStatus.Done && consumed == source.Length
            ? written
            : throw new InvalidOperationException("Could not complete gzip compression within the tile buffer.");
#else
        _ = gzipEncoder;
        using var target = new MemoryStream(output, offset, capacity, writable: true);
        target.SetLength(0);
        try
        {
            using var gzip = new GZipStream(target, (CompressionLevel)Fastest, leaveOpen: true);
            gzip.Write(source);
        }
        catch (NotSupportedException ex)
        {
            // A fixed-size memory stream refuses to grow past the tile buffer.
            throw new InvalidOperationException("Could not complete gzip compression within the tile buffer.", ex);
        }

        return (int)target.Length;
#endif
    }
}
