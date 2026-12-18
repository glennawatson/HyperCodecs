// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Writes PNG from packed or strided grayscale, colour, and indexed raster samples.</summary>
public static class PngEncoder
{
    /// <summary>The size of the IHDR payload defined by PNG (2003) section 11.2.2.</summary>
    private const int HeaderLength = 13;

    /// <summary>The bit-depth field in IHDR.</summary>
    private const int DepthOffset = 8;

    /// <summary>The colour-type field in IHDR.</summary>
    private const int ColorOffset = 9;

    /// <summary>The interlace method field at the end of IHDR.</summary>
    private const int InterlaceOffset = HeaderLength - 1;

    /// <summary>The Adam7 interlace method number in IHDR.</summary>
    private const byte Adam7 = 1;

    /// <summary>The number of equally sized sparse scanline buffers.</summary>
    private const int GatherBuffers = 2;

    /// <summary>The maximum number of filter bytes staged at once, excluding the filter code.</summary>
    private const int ScanlineBlockBytes = 16_384;

    /// <summary>The largest payload written to a single IDAT chunk.</summary>
    private const int MaximumChunkPayload = 16_384;

    /// <summary>The smallest IDAT reservation, allowing for zlib framing of tiny images.</summary>
    private const int MinimumChunkPayload = 256;

    /// <summary>Gets the eight-byte PNG signature.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Appends a PNG, optionally using Adam7 for progressive display.</summary>
    /// <param name="pixels">The top-down, packed RGBA8 source with straight alpha.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="interlaced">True to use Adam7; false to write the rows in order.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel count does not match the dimensions.</exception>
    /// <exception cref="InvalidDataException">The dimensions do not fit in a packed RGBA buffer.</exception>
    public static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, bool interlaced, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        Encode(pixels, PngRaster.PackedRedGreenBlueAlpha(size, interlaced), ref destination, cancellationToken);
    }

    /// <summary>Appends a PNG directly from the supplied rows without allocating a second raster.</summary>
    /// <param name="pixels">Top-down samples with optional padding between rows. Padding after the last row is not required.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="stride">The positive byte distance between the starts of consecutive rows.</param>
    /// <param name="layout">The input sample order. Premultiplied input is converted to straight alpha.</param>
    /// <param name="interlaced">True to use Adam7; false to write the rows in order.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, stride, pixel layout, or source length are invalid.</exception>
    public static void Encode(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        int stride,
        PngInputLayout layout,
        bool interlaced,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var raster = PngRaster.Validate(pixels, size, stride, layout, interlaced);
        Encode(pixels, in raster, ref destination, cancellationToken);
    }

    /// <summary>Appends a PNG preserving every bit of the supplied 16-bit samples.</summary>
    /// <param name="samples">Top-down native 16-bit samples, with optional padding between rows.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="stride">The distance between row starts measured in 16-bit samples, not bytes.</param>
    /// <param name="layout">The sample order, with straight alpha when present.</param>
    /// <param name="interlaced">True to use Adam7; false to write the rows in order.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The layout, dimensions, stride, or sample count is invalid.</exception>
    public static void Encode16(
        ReadOnlySpan<ushort> samples,
        ImageSize size,
        int stride,
        Png16BitLayout layout,
        bool interlaced,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var raster = PngRaster.ValidateWords(samples.Length, size, stride, layout, interlaced);
        Encode(MemoryMarshal.AsBytes(samples), in raster, ref destination, cancellationToken);
    }

    /// <summary>Appends a grayscale PNG at the selected sample depth without rescaling the source values.</summary>
    /// <param name="samples">One byte per pixel, top-down, with values between zero and the maximum for the depth.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="stride">The distance between row starts in bytes.</param>
    /// <param name="depth">The number of bits to write per sample.</param>
    /// <param name="interlaced">True to use Adam7; false to write the rows in order.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels validation or encoding. The writer may contain partial output once encoding starts.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The raster geometry or a grayscale value is out of range.</exception>
    public static void EncodeGrayscale(
        ReadOnlySpan<byte> samples,
        ImageSize size,
        int stride,
        PngGrayscaleDepth depth,
        bool interlaced,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        if (depth is not (PngGrayscaleDepth.One or PngGrayscaleDepth.Two or PngGrayscaleDepth.Four or PngGrayscaleDepth.Eight))
        {
            throw new ArgumentOutOfRangeException(nameof(depth), depth, "Unknown PNG grayscale depth.");
        }

        var header = new PngHeader(size, 1 << (int)depth, PngHeader.Gray, interlaced);
        var raster = PngRaster.ValidateSingleChannel(samples, header, stride, (byte)((1 << header.Depth) - 1), nameof(samples), cancellationToken);
        Encode(samples, in raster, ref destination, cancellationToken);
    }

    /// <summary>Appends an indexed PNG using the smallest bit depth that fits the supplied palette.</summary>
    /// <param name="indices">One palette index per pixel, top-down, with optional padding between rows.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="stride">The distance between row starts in bytes.</param>
    /// <param name="redGreenBlueAlphaPalette">One to 256 palette entries, each four bytes in straight RGBA order.</param>
    /// <param name="interlaced">True to use Adam7; false to write the rows in order.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels validation or encoding. The writer may contain partial output once encoding starts.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The palette, raster geometry, or a pixel index is invalid.</exception>
    public static void EncodeIndexed(
        ReadOnlySpan<byte> indices,
        ImageSize size,
        int stride,
        ReadOnlySpan<byte> redGreenBlueAlphaPalette,
        bool interlaced,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var depth = PngPaletteWriter.GetDepth(redGreenBlueAlphaPalette, out var lastIndex);
        var header = new PngHeader(size, depth, PngHeader.Indexed, interlaced);
        var raster = PngRaster.ValidateSingleChannel(indices, header, stride, lastIndex, nameof(indices), cancellationToken);
        WriteHeader(header, ref destination, cancellationToken);
        PngPaletteWriter.Write(redGreenBlueAlphaPalette, ref destination, cancellationToken);
        EncodeRaster(indices, in raster, ref destination, cancellationToken);
    }

    /// <summary>Appends a complete PNG without retaining the source pixels or duplicating the whole encoded image.</summary>
    /// <param name="pixels">The validated top-down, packed RGBA8 source with straight alpha.</param>
    /// <param name="size">The validated dimensions in pixels.</param>
    /// <param name="destination">The writer to which the PNG is appended.</param>
    /// <param name="cancellationToken">Cancels filtering and chunk writes. The writer may contain a partial PNG.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, ref destination, cancellationToken);

    /// <summary>Appends a complete PNG without boxing a value-type writer.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="pixels">The validated top-down, packed RGBA8 source with straight alpha.</param>
    /// <param name="size">The validated dimensions in pixels.</param>
    /// <param name="destination">The writer to which the PNG is appended.</param>
    /// <param name="cancellationToken">Cancels filtering and chunk writes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode<TWriter>(ReadOnlySpan<byte> pixels, ImageSize size, ref TWriter destination, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte> => Encode(pixels, PngRaster.PackedRedGreenBlueAlpha(size, interlaced: false), ref destination, cancellationToken);

    /// <summary>Writes the PNG signature and fixed RGBA8 IHDR layout.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="interlaced">Whether to write Adam7 passes.</param>
    /// <param name="destination">The PNG writer.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteHeader(ImageSize size, bool interlaced, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        WriteHeader(new(size, PngHeader.ByteBits, PngHeader.RedGreenBlueAlpha, interlaced), ref destination, cancellationToken);

    /// <summary>Sizes a bounded filter buffer that can be reused for every image with this width.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="interlaced">Whether to reserve space for gathering sparse rows.</param>
    /// <returns>The total space required for filtering.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetScratchLength(ImageSize size, bool interlaced) => GetScratchLength(PngRaster.PackedRedGreenBlueAlpha(size, interlaced));

    /// <summary>Chooses a bounded chunk size based on the uncompressed image size.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <returns>The maximum compressed bytes per chunk.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetChunkPayloadCapacity(ImageSize size) =>
        GetChunkPayloadCapacity(new PngHeader(size, PngHeader.ByteBits, PngHeader.RedGreenBlueAlpha, Interlaced: false));

    /// <summary>Writes one independent zlib stream using the PNG SIMD filter traversal.</summary>
    /// <param name="compression">The operation-owned compressor.</param>
    /// <param name="pixels">The validated top-down packed RGBA8 samples.</param>
    /// <param name="size">The dimensions of the image.</param>
    /// <param name="interlaced">Whether to write Adam7 passes.</param>
    /// <param name="scratch">Reusable filter space sized for the image width.</param>
    /// <param name="destination">Receives the compressed PNG chunks.</param>
    /// <param name="sequence">The next fdAT sequence number, or the IDAT sentinel.</param>
    /// <returns>The next unused sequence number, or the IDAT sentinel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint WriteImageData(
        in PngDeflateSession<IBufferWriter<byte>> compression,
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        bool interlaced,
        scoped Span<byte> scratch,
        IBufferWriter<byte> destination,
        uint sequence) =>
        WriteImageData(in compression, pixels, PngRaster.PackedRedGreenBlueAlpha(size, interlaced), scratch, ref destination, sequence);

    /// <summary>Appends a PNG using bounded filter workspace.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="pixels">The validated source pixels.</param>
    /// <param name="raster">The validated input and output layouts.</param>
    /// <param name="destination">Receives the encoded image.</param>
    /// <param name="cancellationToken">Cancels the encode.</param>
    private static void Encode<TWriter>(ReadOnlySpan<byte> pixels, in PngRaster raster, ref TWriter destination, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>
    {
        WriteHeader(raster.Header, ref destination, cancellationToken);
        EncodeRaster(pixels, in raster, ref destination, cancellationToken);
    }

    /// <summary>Appends the IDAT sequence and IEND after the image header and any palette.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="pixels">The validated source pixels.</param>
    /// <param name="raster">The source and encoded layouts.</param>
    /// <param name="destination">The writer after the image header and optional palette.</param>
    /// <param name="cancellationToken">Cancels filtering or chunk writes.</param>
    private static void EncodeRaster<TWriter>(ReadOnlySpan<byte> pixels, in PngRaster raster, ref TWriter destination, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>
    {
        var length = GetScratchLength(in raster);
        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            using var compression = PngDeflateSession<TWriter>.Open(destination, GetChunkPayloadCapacity(raster.Header), cancellationToken);
            _ = WriteImageData(in compression, pixels, in raster, rented.AsSpan(0, length), ref destination, PngIdatBuffer.DefaultImage);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }

        PngEncodedChunk.Write(ref destination, PngChunk.End, [], cancellationToken);
    }

    /// <summary>Sizes the filter output block, including the filter code.</summary>
    /// <param name="header">The encoded image layout.</param>
    /// <returns>The bounded number of filter output bytes.</returns>
    private static int GetBlockLength(PngHeader header)
    {
        var filterStride = header.FilterStride;
        var alignedLength = (ScanlineBlockBytes / filterStride) * filterStride;
        return (int)Math.Min(header.RowBytes(header.Size.Width), alignedLength) + 1;
    }

    /// <summary>Reserves filter output and bounded gather space including a block's left neighbour.</summary>
    /// <param name="raster">The input and encoded sample layouts.</param>
    /// <returns>The total number of scratch bytes.</returns>
    private static int GetScratchLength(in PngRaster raster)
    {
        const int SparseStride = 2;
        var header = raster.Header;
        var block = GetBlockLength(header);
        var gatherWidth = header.Interlaced ? 1 + ((header.Size.Width - 1) / SparseStride) : 0;
        if (raster.RequiresConversion)
        {
            gatherWidth = header.Size.Width;
        }

        var gather = (int)Math.Min(header.RowBytes(gatherWidth), block - 1 + header.FilterStride);
        return block + (gather * GatherBuffers);
    }

    /// <summary>Sizes an IDAT reservation for the encoded layout.</summary>
    /// <param name="header">The encoded image layout.</param>
    /// <returns>The maximum compressed bytes per chunk.</returns>
    private static int GetChunkPayloadCapacity(PngHeader header) =>
        (int)Math.Clamp((header.RowBytes(header.Size.Width) + 1) * header.Size.Height, MinimumChunkPayload, MaximumChunkPayload);

    /// <summary>Writes the PNG signature and IHDR through the concrete writer.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="layout">The colour type, depth, dimensions, and interlace method.</param>
    /// <param name="destination">The PNG writer.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    private static void WriteHeader<TWriter>(PngHeader layout, ref TWriter destination, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>
    {
        cancellationToken.ThrowIfCancellationRequested();
        Signature.CopyTo(destination.GetSpan(Signature.Length));
        destination.Advance(Signature.Length);
        Span<byte> header = stackalloc byte[HeaderLength];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, layout.Size.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[sizeof(int)..], layout.Size.Height);
        header[DepthOffset] = (byte)layout.Depth;
        header[ColorOffset] = (byte)layout.Color;
        header[InterlaceOffset] = layout.Interlaced ? Adam7 : (byte)0;
        PngEncodedChunk.Write(ref destination, PngChunk.Header, header, cancellationToken);
    }

    /// <summary>Writes filtered image data through the concrete chunk writer.</summary>
    /// <typeparam name="TWriter">The concrete writer type.</typeparam>
    /// <param name="compression">The operation-owned compressor.</param>
    /// <param name="pixels">The validated top-down samples.</param>
    /// <param name="raster">The validated input and output layouts.</param>
    /// <param name="scratch">Reusable filter space sized for the image width.</param>
    /// <param name="destination">Receives the compressed PNG chunks.</param>
    /// <param name="sequence">The next fdAT sequence number, or the IDAT sentinel.</param>
    /// <returns>The next unused sequence number, or the IDAT sentinel.</returns>
    private static uint WriteImageData<TWriter>(
        in PngDeflateSession<TWriter> compression,
        ReadOnlySpan<byte> pixels,
        in PngRaster raster,
        scoped Span<byte> scratch,
        ref TWriter destination,
        uint sequence)
        where TWriter : IBufferWriter<byte>
    {
        var rowBytes = raster.SourceRowBytes;
        var header = raster.Header;
        if (!header.Interlaced && raster.Layout == PngInputLayout.RedGreenBlueAlpha8 && raster.Stride == rowBytes)
        {
            var rows = new PngFilteredRows(pixels[..(rowBytes * header.Size.Height)], rowBytes);
            return compression.Encode(rows, scratch, ref destination, sequence);
        }

        var blockLength = GetBlockLength(header);
        var gather = scratch[blockLength..];
        var gatherLength = gather.Length / GatherBuffers;
        var passes = new PngPassRows(pixels, in raster, gather[..gatherLength], gather[gatherLength..]);
        return compression.Encode(passes, scratch[..blockLength], ref destination, sequence);
    }
}
