// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Png;

/// <summary>Decodes PNG image data into caller-owned buffers.</summary>
internal static class PngImage
{
    /// <summary>The PNG signature length.</summary>
    internal const int SignatureLength = sizeof(ulong);

    /// <summary>The first word of the PNG signature.</summary>
    private const uint SignatureFirst = 0x89504E47;

    /// <summary>The last word of the PNG signature.</summary>
    private const uint SignatureLast = 0x0D0A1A0A;

    /// <summary>Checks whether the stream starts with the PNG signature.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the signature matches.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) => source.Length >= SignatureLength
        && BinaryPrimitives.ReadUInt32BigEndian(source) == SignatureFirst
        && BinaryPrimitives.ReadUInt32BigEndian(source[sizeof(uint)..]) == SignatureLast;

    /// <summary>Reads the dimensions from the validated PNG header.</summary>
    /// <param name="source">The encoded image with a PNG signature.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var position = SignatureLength;
        return ReadHeader(source, ref position, cancellationToken).Size;
    }

    /// <summary>Decodes the default image into straight-alpha RGBA bytes.</summary>
    /// <param name="source">The encoded PNG.</param>
    /// <param name="destination">The output pixel buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer does not fit the image.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var position = SignatureLength;
        var header = ReadHeader(source.Span, ref position, cancellationToken);
        return Decode(source, destination, header, position, cancellationToken);
    }

    /// <summary>Decodes a PNG whose header has already been validated.</summary>
    /// <param name="source">The full PNG source.</param>
    /// <param name="destination">The packed straight-alpha output.</param>
    /// <param name="header">The parsed image header.</param>
    /// <param name="position">The first chunk offset after the header.</param>
    /// <param name="cancellationToken">Cancels decoding and reconstruction.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, PngHeader header, int position, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, header.Size.RedGreenBlueAlphaByteCount, nameof(destination));

        return DecodeRows(source, destination, header, position, header.Size.Width * ImageSize.PixelBytes, cancellationToken);
    }

    /// <summary>Reads validated IDAT payloads and reconstructs the default image row by row.</summary>
    /// <typeparam name="TSample">A byte for RGBA8 or a word for RGBA16.</typeparam>
    /// <param name="source">The full encoded PNG.</param>
    /// <param name="destination">The caller-owned output.</param>
    /// <param name="header">The validated layout.</param>
    /// <param name="position">The first chunk offset after IHDR.</param>
    /// <param name="stride">The output row distance in samples.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    internal static ImageSize DecodeRows<TSample>(ReadOnlyMemory<byte> source, Span<TSample> destination, PngHeader header, int position, int stride, CancellationToken cancellationToken)
        where TSample : unmanaged
    {
        var data = PngData.Read(source.Span, position, header, cancellationToken);
        var alpha = data.Transparency.Data(source.Span);
        Span<uint> palette = stackalloc uint[PngData.MaximumPaletteEntries];
        palette = BuildPalette(source.Span, header, in data, alpha, palette);
        var output = new PngDecodedRaster(header, stride, PngPixelFormat.ColorKey(alpha, header), PngRowMode.Copy, palette.Length);
        PngStreamingScanlines.Decode(source, in data, destination, in output, palette, cancellationToken);
        return header.Size;
    }

    /// <summary>Reads the first chunk, which must be IHDR.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="position">The start of the first chunk.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The header.</returns>
    /// <exception cref="InvalidDataException">The first chunk is not IHDR.</exception>
    internal static PngHeader ReadHeader(ReadOnlySpan<byte> source, ref int position, CancellationToken cancellationToken)
    {
        var chunk = PngChunk.Read(source, ref position, cancellationToken);
        return chunk.Type == PngChunk.Header
            ? PngHeader.Read(chunk.Data(source))
            : throw new InvalidDataException("The first PNG chunk is not IHDR.");
    }

    /// <summary>Builds a table only for indexed images.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="header">The PNG layout.</param>
    /// <param name="data">The validated chunk ranges.</param>
    /// <param name="alpha">The optional transparency values.</param>
    /// <param name="target">Storage for the palette.</param>
    /// <returns>The populated portion of the table.</returns>
    internal static Span<uint> BuildPalette(scoped ReadOnlySpan<byte> source, PngHeader header, scoped in PngData data, scoped ReadOnlySpan<byte> alpha, Span<uint> target)
    {
        var length = header.Color == PngHeader.Indexed ? data.Palette.Length / PngData.PaletteStride : 0;
        target = target[..length];
        PngPixelFormat.BuildPalette(data.Palette.Data(source), alpha, target);
        return target;
    }
}
