// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Images.Xbm;

namespace HyperCodecs.Images;

/// <summary>Reads monochrome X10 and X11 bitmaps without evaluating C source.</summary>
public static class XbmImages
{
    /// <summary>Reads the dimensions and hotspot without reading the pixel initializer.</summary>
    /// <param name="source">An encoded XBM file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions and hotspot coordinates.</returns>
    /// <exception cref="InvalidDataException">The XBM declarations are invalid.</exception>
    public static XbmImageInformation GetInformation(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var reader = new XbmReader(source, cancellationToken);
        return XbmHeader.Read(ref reader).Information;
    }

    /// <summary>Writes packed, top-down RGBA8 pixels with set bits black and clear bits white.</summary>
    /// <param name="source">An encoded XBM file.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel, not overlapping the source.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions and hotspot coordinates.</returns>
    /// <exception cref="InvalidDataException">The bitmap is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer is too small.</exception>
    /// <exception cref="ArgumentException">The output buffer overlaps the input.</exception>
    public static XbmImageInformation Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var reader = new XbmReader(source, cancellationToken);
        var (information, unitBits) = XbmHeader.Read(ref reader);
        var byteCount = information.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));
        if (source.Overlaps(destination[..byteCount]))
        {
            throw new ArgumentException("The XBM output buffer overlaps the input.", nameof(destination));
        }

        var pixels = MemoryMarshal.Cast<byte, uint>(destination[..byteCount]);
        for (var row = 0; row < pixels.Length; row += information.Size.Width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DecodeRow(ref reader, pixels.Slice(row, information.Size.Width), unitBits);
        }

        while (!reader.TryConsume((byte)'}'))
        {
            _ = ReadUnit(ref reader, unitBits);
        }

        _ = reader.TryConsume((byte)';');
        reader.RequireEnd();
        return information;
    }

    /// <summary>Checks whether the source starts with an XBM metadata declaration.</summary>
    /// <param name="source">The candidate source.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether the first declaration names an XBM metadata field.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        XbmHeader.Matches(source, cancellationToken);

    /// <summary>Expands one row and ignores the unused bits of the final storage unit.</summary>
    /// <param name="reader">The initializer reader.</param>
    /// <param name="row">The output pixels.</param>
    /// <param name="unitBits">The size of an initializer unit in bits.</param>
    private static void DecodeRow(ref XbmReader reader, Span<uint> row, int unitBits)
    {
        while (!row.IsEmpty)
        {
            var bits = ReadUnit(ref reader, unitBits);
            var count = Math.Min(unitBits, row.Length);
            XbmPixels.Expand(bits, row[..count]);
            row = row[count..];
        }
    }

    /// <summary>Reads one byte or word initializer followed by a comma or the closing brace.</summary>
    /// <param name="reader">The initializer reader.</param>
    /// <param name="unitBits">The size of an initializer unit in bits.</param>
    /// <returns>The bit pattern stored in the unit.</returns>
    /// <exception cref="InvalidDataException">The value is out of range or has no separator.</exception>
    private static int ReadUnit(ref XbmReader reader, int unitBits)
    {
        var value = reader.ReadInteger();
        var limit = 1 << unitBits;
        if (value < -(limit >> 1) || value >= limit)
        {
            throw new InvalidDataException("An XBM initializer value does not fit its storage unit.");
        }

        if (!reader.TryConsume((byte)',') && !reader.Peek((byte)'}'))
        {
            throw new InvalidDataException("Expected a comma or the end of the XBM initializer.");
        }

        return value;
    }
}
