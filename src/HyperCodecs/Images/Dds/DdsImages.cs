// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Dds;

namespace HyperCodecs.Images;

/// <summary>Reads and writes DDS two-dimensional textures and their mipmap levels.</summary>
public static class DdsImages
{
    /// <summary>Reads the dimensions of the largest mipmap level from the DDS header.</summary>
    /// <param name="source">The DDS file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions of the largest mipmap level.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        DdsHeader.Read(source, cancellationToken).Size;

    /// <summary>Reads the dimensions of a mipmap level from the DDS header.</summary>
    /// <param name="source">The DDS file.</param>
    /// <param name="level">The zero-based mipmap level, largest first.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The requested level's dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, int level, CancellationToken cancellationToken) =>
        ReadLevelSize(DdsHeader.Read(source, cancellationToken), level);

    /// <summary>Reads the number of stored mipmap levels from the DDS header.</summary>
    /// <param name="source">The DDS file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The total number of levels, including the largest level.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetMipmapLevelCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        DdsHeader.Read(source, cancellationToken).LevelCount;

    /// <summary>Decodes the largest mipmap level to packed, straight-alpha RGBA8.</summary>
    /// <param name="source">The DDS file.</param>
    /// <param name="redGreenBlueAlpha">The destination for top-down RGBA8 pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> redGreenBlueAlpha, CancellationToken cancellationToken) =>
        Decode(source, 0, redGreenBlueAlpha, cancellationToken);

    /// <summary>Decodes a mipmap level to packed, straight-alpha RGBA8.</summary>
    /// <param name="source">The DDS file.</param>
    /// <param name="level">The zero-based mipmap level, largest first.</param>
    /// <param name="redGreenBlueAlpha">The destination for top-down RGBA8 pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <remarks>Signed BC4 and BC5 samples map -1 to 0 and +1 to 255. Missing colour channels are zero and missing alpha is opaque. sRGB values are retained without a transfer conversion.</remarks>
    public static ImageSize Decode(ReadOnlySpan<byte> source, int level, Span<byte> redGreenBlueAlpha, CancellationToken cancellationToken)
    {
        var header = DdsHeader.Read(source, cancellationToken);
        var size = ReadLevelSize(header, level);
        var location = DdsMipmapLayout.Locate(header, source.Length, level, cancellationToken);
        var required = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(redGreenBlueAlpha.Length, required, nameof(redGreenBlueAlpha));
        var payload = source.Slice(location.Offset, location.Length);
        var pixels = redGreenBlueAlpha[..required];
        if (header.Storage.IsCompressed)
        {
            DdsBlockRows.Decode(payload, pixels, size, location.Pitch, header.Storage.Block, cancellationToken);
        }
        else
        {
            DdsPixelRows.Decode(payload, pixels, location, header.Storage.Masks, cancellationToken);
        }

        if (header.Storage.Masks.Alpha != 0 || header.Storage.Block is DdsBlockFormat.Bc1 or DdsBlockFormat.Bc2 or DdsBlockFormat.Bc3 or DdsBlockFormat.Bc7)
        {
            DdsAlpha.Apply(pixels, size, header.Storage.Alpha, cancellationToken);
        }

        return size;
    }

    /// <summary>Writes a single mipmap level in the lossless legacy RGBA8 layout.</summary>
    /// <param name="redGreenBlueAlpha">The top-down straight-alpha RGBA8 pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The encoded DDS destination.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(redGreenBlueAlpha, size, DdsEncoding.RedGreenBlueAlpha32, destination, cancellationToken);

    /// <summary>Writes a single mipmap level in the selected DDS storage format.</summary>
    /// <param name="redGreenBlueAlpha">The top-down straight-alpha RGBA8 pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="encoding">The DDS storage format.</param>
    /// <param name="destination">The encoded DDS destination.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size, DdsEncoding encoding, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeMipmapChain(redGreenBlueAlpha, size, 1, encoding, destination, cancellationToken);

    /// <summary>Writes the provided mipmap levels in the selected DDS storage format.</summary>
    /// <param name="redGreenBlueAlpha">The concatenated, top-down straight-alpha RGBA8 levels, largest first and without padding.</param>
    /// <param name="size">The largest level's dimensions.</param>
    /// <param name="levelCount">The number of supplied levels, including the largest level.</param>
    /// <param name="encoding">The DDS storage format.</param>
    /// <param name="destination">The encoded DDS destination.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeMipmapChain(
        ReadOnlySpan<byte> redGreenBlueAlpha,
        ImageSize size,
        int levelCount,
        DdsEncoding encoding,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        DdsEncoder.Encode(redGreenBlueAlpha, size, levelCount, encoding, destination, cancellationToken);

    /// <summary>Identifies the DDS file signature.</summary>
    /// <param name="source">The file bytes.</param>
    /// <returns>Whether the DDS signature is present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => DdsHeader.Matches(source);

    /// <summary>Validates and reads a mipmap level's dimensions.</summary>
    /// <param name="header">The checked DDS header.</param>
    /// <param name="level">The requested level.</param>
    /// <returns>The level's dimensions.</returns>
    private static ImageSize ReadLevelSize(in DdsHeader header, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, header.LevelCount);
        return DdsHeader.SizeAt(header.Size, level);
    }
}
