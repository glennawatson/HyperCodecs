// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Decodes PNG pixels without reducing sixteen-bit sample precision.</summary>
public static class PngDecoder
{
    /// <summary>Reads the default PNG or APNG layout and validates its chunks without inflating image data.</summary>
    /// <param name="source">The encoded file. Keep its bytes unchanged while using the returned view.</param>
    /// <param name="cancellationToken">Cancels parsing and chunk validation.</param>
    /// <returns>The original sample layout, palette and transparency, with a decoder for packed rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PngPackedImage OpenPacked(ReadOnlyMemory<byte> source, CancellationToken cancellationToken) =>
        OpenPackedCore(source.Span, MemoryInput.GetOwner(source), cancellationToken);

    /// <summary>Reads the default PNG or APNG layout directly from borrowed bytes without inflating image data.</summary>
    /// <param name="source">The encoded file. Keep its bytes unchanged while using the returned view.</param>
    /// <param name="cancellationToken">Cancels parsing and chunk validation.</param>
    /// <returns>The original sample layout, palette and transparency, with a decoder for packed rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PngPackedImage OpenPackedSpan(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        OpenPackedCore(source, null, cancellationToken);

    /// <summary>Writes the default image as packed, top-down, straight-alpha RGBA16 without colour management.</summary>
    /// <param name="source">The encoded PNG or APNG.</param>
    /// <param name="destination">The output buffer, with four words per pixel. Lower source depths are scaled to the full word range.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The dimensions of the default image.</returns>
    /// <exception cref="InvalidDataException">The PNG is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer is too short.</exception>
    public static ImageSize DecodeRedGreenBlueAlpha16(ReadOnlyMemory<byte> source, Span<ushort> destination, CancellationToken cancellationToken)
    {
        var position = PngImage.SignatureLength;
        var header = ReadHeader(source.Span, ref position, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, header.Size.RedGreenBlueAlphaSampleCount, nameof(destination));
        return PngImage.DecodeRows(source, destination, header, position, header.Size.Width * PngWidePixels.Channels, cancellationToken);
    }

    /// <summary>Writes the default image as top-down, straight-alpha RGBA16 into rows with optional padding.</summary>
    /// <param name="source">The encoded PNG or APNG.</param>
    /// <param name="destination">The output buffer. Padding between rows is left unchanged.</param>
    /// <param name="stride">The distance between row starts in words, at least four words per pixel.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The dimensions of the default image.</returns>
    /// <exception cref="InvalidDataException">The PNG is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The stride is too short or the destination does not fit the rows.</exception>
    public static ImageSize DecodeRedGreenBlueAlpha16(ReadOnlyMemory<byte> source, Span<ushort> destination, int stride, CancellationToken cancellationToken)
    {
        var position = PngImage.SignatureLength;
        var header = ReadHeader(source.Span, ref position, cancellationToken);
        var rowSamples = (long)header.Size.Width * PngWidePixels.Channels;
        ArgumentOutOfRangeException.ThrowIfLessThan((long)stride, rowSamples, nameof(stride));
        var samples = ((long)stride * (header.Size.Height - 1)) + rowSamples;
        ArgumentOutOfRangeException.ThrowIfLessThan((long)destination.Length, samples, nameof(destination));
        return PngImage.DecodeRows(source, destination, header, position, stride, cancellationToken);
    }

    /// <summary>Validates the default image layout and records the optional memory owner.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="sourceOwner">The owner when the span is backed by a memory manager.</param>
    /// <param name="cancellationToken">Cancels parsing and chunk validation.</param>
    /// <returns>The validated image view.</returns>
    private static PngPackedImage OpenPackedCore(ReadOnlySpan<byte> source, MemoryManager<byte>? sourceOwner, CancellationToken cancellationToken)
    {
        var position = PngImage.SignatureLength;
        var header = ReadHeader(source, ref position, cancellationToken);
        return new(source, sourceOwner, header, PngData.Read(source, position, header, cancellationToken));
    }

    /// <summary>Validates the signature and reads the required image header.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="position">The offset after the PNG signature, advanced past the header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The validated image header.</returns>
    /// <exception cref="InvalidDataException">The PNG signature is missing.</exception>
    private static PngHeader ReadHeader(ReadOnlySpan<byte> source, ref int position, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return PngImage.Matches(source)
            ? PngImage.ReadHeader(source, ref position, cancellationToken)
            : throw new InvalidDataException("Invalid PNG signature.");
    }
}
