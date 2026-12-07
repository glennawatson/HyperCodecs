// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

using HyperCodecs.Images.WindowsIcons;

using static HyperCodecs.Images.WindowsIcons.WindowsIconDirectory;

namespace HyperCodecs.Images;

/// <summary>Reads individual images from a Windows icon file in directory order.</summary>
public static class IcoImages
{
    /// <summary>Counts the images listed in the icon directory.</summary>
    /// <param name="source">The encoded ICO file.</param>
    /// <param name="cancellationToken">Cancels directory parsing.</param>
    /// <returns>The number of images.</returns>
    /// <exception cref="InvalidDataException">The icon directory is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetImageCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        WindowsIconDirectory.ReadCount(source, IconType, cancellationToken);

    /// <summary>Reads the dimensions of an icon image without decoding its pixels.</summary>
    /// <param name="source">The encoded ICO file.</param>
    /// <param name="imageIndex">The zero-based index in the directory.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The image dimensions in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The image index is outside the directory.</exception>
    /// <exception cref="InvalidDataException">The icon directory or image header is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, int imageIndex, CancellationToken cancellationToken) =>
        GetEntrySize(source, WindowsIconDirectory.ReadEntry(source, IconType, imageIndex, cancellationToken), cancellationToken);

    /// <summary>Writes an icon image as packed, top-down, straight-alpha RGBA8.</summary>
    /// <param name="source">The encoded ICO file.</param>
    /// <param name="imageIndex">The zero-based index in the directory.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The image index is outside the directory or the destination is too short.</exception>
    /// <exception cref="InvalidDataException">The icon directory or image data is invalid.</exception>
    /// <remarks>Legacy mask pixels that require a background colour for XOR compositing are represented as transparent.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize Decode(ReadOnlyMemory<byte> source, int imageIndex, Span<byte> destination, CancellationToken cancellationToken) =>
        DecodeEntry(source, WindowsIconDirectory.ReadEntry(source.Span, IconType, imageIndex, cancellationToken), destination, cancellationToken);

    /// <summary>Checks for an ICO file directory signature.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the file starts with an ICO directory.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => WindowsIconDirectory.Matches(source, IconType);

    /// <summary>Reads the dimensions of the largest icon image.</summary>
    /// <param name="source">The encoded ICO file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The image dimensions in pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ImageSize GetDefaultSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        GetEntrySize(source, WindowsIconDirectory.SelectLargest(source, IconType, cancellationToken), cancellationToken);

    /// <summary>Writes the largest icon image as packed, top-down, straight-alpha RGBA8.</summary>
    /// <param name="source">The encoded ICO file.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions in pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ImageSize DecodeDefault(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken) =>
        DecodeEntry(source, WindowsIconDirectory.SelectLargest(source.Span, IconType, cancellationToken), destination, cancellationToken);

    /// <summary>Reads the dimensions from the selected icon payload.</summary>
    /// <param name="source">The encoded ICO file.</param>
    /// <param name="entry">The bounds and declared dimensions of the payload.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The image dimensions in pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ImageSize GetEntrySize(ReadOnlySpan<byte> source, WindowsIconEntry entry, CancellationToken cancellationToken) =>
        WindowsIconImage.GetSize(source.Slice(entry.Offset, entry.Length), entry.Size, cancellationToken);

    /// <summary>Decodes the selected icon payload to the destination.</summary>
    /// <param name="source">The encoded ICO file.</param>
    /// <param name="entry">The bounds and declared dimensions of the payload.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions in pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ImageSize DecodeEntry(ReadOnlyMemory<byte> source, WindowsIconEntry entry, Span<byte> destination, CancellationToken cancellationToken) =>
        WindowsIconImage.Decode(source.Slice(entry.Offset, entry.Length), entry.Size, destination, cancellationToken);
}
