// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Bmp;

/// <summary>Locates the bitmap information header and pixels within a BMP file.</summary>
/// <param name="FileSize">The declared BMP file size in bytes.</param>
/// <param name="PixelOffset">The offset of the pixel array relative to the DIB header.</param>
internal readonly record struct BmpFileHeader(int FileSize, int PixelOffset)
{
    /// <summary>The size of BITMAPFILEHEADER.</summary>
    internal const int Length = 14;

    /// <summary>The offset of bfOffBits.</summary>
    private const int PixelOffsetField = 10;

    /// <summary>Checks whether the input begins with the BMP file signature.</summary>
    /// <param name="source">The candidate BMP file.</param>
    /// <returns>Whether the signature matches.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => source.StartsWith("BM"u8);

    /// <summary>Reads the bounds of the file and the pixel data.</summary>
    /// <param name="source">The BMP bytes.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The file header bounds.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static BmpFileHeader Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken) => Read(source, BmpRasterReadMode.Strict, cancellationToken);

    /// <summary>Reads the pixel offset using the requested bound on the BMP file size.</summary>
    /// <param name="source">The BMP bytes.</param>
    /// <param name="mode">Whether to use the declared size or the validated input extent.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The file header bounds.</returns>
    /// <exception cref="InvalidDataException">The signature or file bounds are invalid.</exception>
    internal static BmpFileHeader Read(ReadOnlySpan<byte> source, BmpRasterReadMode mode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < Length || !Matches(source))
        {
            throw new InvalidDataException("Invalid BMP file header.");
        }

        var size = mode == BmpRasterReadMode.Compatible
            ? (uint)source.Length
            : BinaryPrimitives.ReadUInt32LittleEndian(source[sizeof(ushort)..]);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(source[PixelOffsetField..]);
        if (size > source.Length || offset <= Length || offset > size)
        {
            throw new InvalidDataException("The BMP file size or pixel offset is invalid.");
        }

        return new((int)size, (int)offset - Length);
    }

    /// <summary>Returns the file data after BITMAPFILEHEADER.</summary>
    /// <param name="source">The full BMP file.</param>
    /// <returns>The DIB bytes and any file-format gaps.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> Dib(ReadOnlySpan<byte> source) => source[Length..FileSize];
}
