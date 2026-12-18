// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.WindowsIcons;

namespace HyperCodecs.Images;

/// <summary>Reads the individual frames of a standalone Windows CUR file.</summary>
public static class CursorImages
{
    /// <summary>Counts the alternate images stored in a cursor file.</summary>
    /// <param name="source">The complete CUR file.</param>
    /// <param name="cancellationToken">Cancels directory parsing.</param>
    /// <returns>The number of available images.</returns>
    /// <exception cref="InvalidDataException">The cursor directory is invalid or truncated.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetFrameCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        WindowsIconDirectory.ReadCount(source, WindowsIconDirectory.CursorType, cancellationToken);

    /// <summary>Reads a frame's dimensions and hotspot without decoding its pixels.</summary>
    /// <param name="source">The complete CUR file.</param>
    /// <param name="index">The zero-based image index in file order.</param>
    /// <param name="cancellationToken">Cancels frame parsing.</param>
    /// <returns>The frame's dimensions and hotspot in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The image index is outside the directory.</exception>
    /// <exception cref="InvalidDataException">The directory, hotspot, or frame header is invalid.</exception>
    public static CursorFrame GetFrameInformation(ReadOnlySpan<byte> source, int index, CancellationToken cancellationToken)
    {
        var entry = WindowsIconDirectory.ReadEntry(source, WindowsIconDirectory.CursorType, index, cancellationToken);
        return GetFrameInformation(source, entry, cancellationToken);
    }

    /// <summary>Writes top-down, straight-alpha RGBA8 for a cursor frame. Pixels that invert the background become transparent.</summary>
    /// <param name="source">The complete CUR file.</param>
    /// <param name="index">The zero-based image index in file order.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels frame decoding.</param>
    /// <returns>The frame's dimensions and hotspot in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The image index is outside the directory or the output buffer is too short.</exception>
    /// <exception cref="InvalidDataException">The directory, hotspot, or frame payload is invalid.</exception>
    public static CursorFrame Decode(ReadOnlyMemory<byte> source, int index, Span<byte> destination, CancellationToken cancellationToken)
    {
        var entry = WindowsIconDirectory.ReadEntry(source.Span, WindowsIconDirectory.CursorType, index, cancellationToken);
        return Decode(source, entry, destination, cancellationToken);
    }

    /// <summary>Checks whether the file starts with a cursor directory signature.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the signature identifies a cursor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => WindowsIconDirectory.Matches(source, WindowsIconDirectory.CursorType);

    /// <summary>Reads the dimensions of the largest cursor frame without decoding pixels.</summary>
    /// <param name="source">The complete CUR file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The visible dimensions in pixels.</returns>
    internal static ImageSize GetDefaultSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var entry = WindowsIconDirectory.SelectLargest(source, WindowsIconDirectory.CursorType, cancellationToken);
        return GetFrameInformation(source, entry, cancellationToken).Size;
    }

    /// <summary>Decodes the largest cursor frame, preferring file order when areas match.</summary>
    /// <param name="source">The complete CUR file.</param>
    /// <param name="destination">The caller-owned RGBA8 buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions in pixels.</returns>
    internal static ImageSize DecodeDefault(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var entry = WindowsIconDirectory.SelectLargest(source.Span, WindowsIconDirectory.CursorType, cancellationToken);
        return Decode(source, entry, destination, cancellationToken).Size;
    }

    /// <summary>Validates metadata against the selected cursor frame payload.</summary>
    /// <param name="source">The complete CUR file.</param>
    /// <param name="entry">The selected directory entry.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions and hotspot of the selected frame.</returns>
    private static CursorFrame GetFrameInformation(ReadOnlySpan<byte> source, WindowsIconEntry entry, CancellationToken cancellationToken)
    {
        ValidateHotspot(entry);
        var size = WindowsIconImage.GetSize(source.Slice(entry.Offset, entry.Length), entry.Size, cancellationToken);
        return new(size, entry.Value1, entry.Value2);
    }

    /// <summary>Decodes a validated directory entry and returns its hotspot.</summary>
    /// <param name="source">The complete CUR file.</param>
    /// <param name="entry">The selected directory entry.</param>
    /// <param name="destination">The caller-owned RGBA8 buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions and hotspot of the selected frame.</returns>
    private static CursorFrame Decode(ReadOnlyMemory<byte> source, WindowsIconEntry entry, Span<byte> destination, CancellationToken cancellationToken)
    {
        ValidateHotspot(entry);
        var size = WindowsIconImage.Decode(source.Slice(entry.Offset, entry.Length), entry.Size, destination, cancellationToken);
        return new(size, entry.Value1, entry.Value2);
    }

    /// <summary>Checks that the hotspot falls within the visible frame.</summary>
    /// <param name="entry">The selected directory entry.</param>
    /// <exception cref="InvalidDataException">The hotspot is outside the visible frame.</exception>
    private static void ValidateHotspot(WindowsIconEntry entry)
    {
        if (entry.Value1 >= entry.Size.Width || entry.Value2 >= entry.Size.Height)
        {
            throw new InvalidDataException("The cursor hotspot is outside the visible frame.");
        }
    }
}
