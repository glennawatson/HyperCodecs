// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Ktx;

namespace HyperCodecs.Images;

/// <summary>Reads KTX 1 and KTX 2 textures and writes RGBA8 and BC7 textures.</summary>
public static class KtxImages
{
    /// <summary>Gets the dimensions of the first image in the largest stored mipmap level.</summary>
    /// <param name="source">The complete KTX file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The image dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        GetSize(source, default, cancellationToken);

    /// <summary>Gets the dimensions of a stored texture image.</summary>
    /// <param name="source">The complete KTX file.</param>
    /// <param name="image">The mipmap level, layer, cube face, and depth slice.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The selected image dimensions.</returns>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, KtxSubimage image, CancellationToken cancellationToken)
    {
        var size = Read(source, image, cancellationToken).Size;
        _ = size.RedGreenBlueAlphaByteCount;
        return size;
    }

    /// <summary>Gets the dimensions and stored image counts of a KTX texture.</summary>
    /// <param name="source">The complete KTX file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The texture information.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static KtxTextureInformation GetInformation(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        Read(source, default, cancellationToken).Texture;

    /// <summary>Decodes the first image in the largest stored mipmap level to straight RGBA8.</summary>
    /// <param name="source">The complete KTX file.</param>
    /// <param name="destination">The output pixels, which must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken) =>
        Decode(source, destination, default, cancellationToken);

    /// <summary>Decodes one stored mipmap, layer, face, and slice to top-left straight RGBA8.</summary>
    /// <param name="source">The complete KTX file.</param>
    /// <param name="destination">The output pixels, which must not overlap the source.</param>
    /// <param name="image">The mipmap level, layer, cube face, and depth slice.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    public static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, KtxSubimage image, CancellationToken cancellationToken)
    {
        var layout = Read(source, image, cancellationToken);
        var required = layout.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, required, nameof(destination));
        KtxLevelDecode.Decode(source, destination[..required], layout, cancellationToken);
        return layout.Size;
    }

    /// <summary>Writes one straight RGBA8 sRGB image as an uncompressed KTX 1 texture.</summary>
    /// <param name="pixels">The top-left, tightly packed RGBA8 image.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The destination writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeVersion1(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeVersion1(pixels, size, KtxTextureEncoding.RedGreenBlueAlpha8, destination, cancellationToken);

    /// <summary>Writes a KTX 1 texture in the selected sRGB format.</summary>
    /// <param name="pixels">The top-left, tightly packed RGBA8 image.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="encoding">The stored texel or block format.</param>
    /// <param name="destination">The destination writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    public static void EncodeVersion1(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        KtxTextureEncoding encoding,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ValidateEncode(pixels, size, destination, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)encoding, (uint)KtxTextureEncoding.Bc7, nameof(encoding));
        KtxVersion1.Write(pixels, size, encoding == KtxTextureEncoding.Bc7, destination, cancellationToken);
    }

    /// <summary>Writes one straight RGBA8 sRGB image as an uncompressed KTX 2 texture.</summary>
    /// <param name="pixels">The top-left, tightly packed RGBA8 image.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The destination writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeVersion2(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeVersion2(pixels, size, KtxTextureEncoding.RedGreenBlueAlpha8, destination, cancellationToken);

    /// <summary>Writes a KTX 2 texture in the selected sRGB format.</summary>
    /// <param name="pixels">The top-left, tightly packed RGBA8 image.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="encoding">The stored texel or block format.</param>
    /// <param name="destination">The destination writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    public static void EncodeVersion2(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        KtxTextureEncoding encoding,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ValidateEncode(pixels, size, destination, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)encoding, (uint)KtxTextureEncoding.Bc7, nameof(encoding));
        KtxVersion2.Write(pixels, size, encoding == KtxTextureEncoding.Bc7, destination, cancellationToken);
    }

    /// <summary>Writes one KTX 2 image with Zstandard supercompression.</summary>
    /// <param name="pixels">The top-left, tightly packed RGBA8 image.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="encoding">The stored texel or block format before supercompression.</param>
    /// <param name="destination">The destination writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    public static void EncodeVersion2Zstandard(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        KtxTextureEncoding encoding,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ValidateEncode(pixels, size, destination, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)encoding, (uint)KtxTextureEncoding.Bc7, nameof(encoding));
        KtxVersion2.WriteZstandard(pixels, size, encoding == KtxTextureEncoding.Bc7, destination, cancellationToken);
    }

    /// <summary>Checks whether the source starts with a KTX 1 or KTX 2 identifier.</summary>
    /// <param name="source">The file bytes.</param>
    /// <returns>Whether a KTX identifier is present.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.StartsWith(KtxVersion1.Signature) || source.StartsWith(KtxVersion2.Signature);

    /// <summary>Dispatches a KTX file by its identifier.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="image">The selected image coordinates.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The selected image layout.</returns>
    /// <exception cref="InvalidDataException">The source lacks a KTX identifier.</exception>
    private static KtxLayout Read(ReadOnlySpan<byte> source, KtxSubimage image, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (source.StartsWith(KtxVersion1.Signature))
        {
            return KtxVersion1.Read(source, image, token);
        }

        return source.StartsWith(KtxVersion2.Signature)
            ? KtxVersion2.Read(source, image, token)
            : throw new InvalidDataException("Missing KTX file identifier.");
    }

    /// <summary>Checks caller arguments before writing any bytes.</summary>
    /// <param name="pixels">The packed input pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The destination writer.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void ValidateEncode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, int.MaxValue / ImageSize.PixelBytes / size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        token.ThrowIfCancellationRequested();
    }
}
