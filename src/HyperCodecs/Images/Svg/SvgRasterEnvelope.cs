// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Text;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>Shares the canonical XML envelope for standalone lossless raster images.</summary>
internal static class SvgRasterEnvelope
{
    /// <summary>The largest header with ten-digit width and height fields.</summary>
    internal const int MaximumHeaderBytes = 320;

    /// <summary>The largest decimal text for a positive 32-bit dimension.</summary>
    private const int DimensionDigits = 10;

    /// <summary>Gets the closing XML after the base64 payload.</summary>
    internal static ReadOnlySpan<byte> Close => "\"/></svg>"u8;

    /// <summary>Gets the XML prefix that identifies the writer's SVG 1.1 form.</summary>
    private static ReadOnlySpan<byte> Open => "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" version=\"1.1\""u8;

    /// <summary>Matches the exact writer envelope for the specified output dimensions.</summary>
    /// <param name="source">The complete SVG document.</param>
    /// <param name="size">The required raster and viewport dimensions.</param>
    /// <returns>The base64 payload, or an empty span for other documents.</returns>
    internal static ReadOnlySpan<byte> Payload(ReadOnlySpan<byte> source, ImageSize size)
    {
        if (!source.StartsWith(Open) || !source.EndsWith(Close))
        {
            return [];
        }

        Span<byte> header = stackalloc byte[MaximumHeaderBytes];
        var length = WriteHeader(header, size);
        return source.Length > length + Close.Length && source.StartsWith(header[..length])
            ? source[length..^Close.Length]
            : [];
    }

    /// <summary>Writes the root, image position and data URL prefix.</summary>
    /// <param name="output">A buffer of at least the maximum header size.</param>
    /// <param name="size">The matching raster and viewport dimensions.</param>
    /// <returns>The number of written bytes.</returns>
    internal static int WriteHeader(Span<byte> output, ImageSize size)
    {
        Span<byte> widthBuffer = stackalloc byte[DimensionDigits];
        Span<byte> heightBuffer = stackalloc byte[DimensionDigits];
        var width = Format(size.Width, widthBuffer);
        var height = Format(size.Height, heightBuffer);
        var cursor = Dimensions(Append(output, Open), width, height);
        cursor = Append(cursor, " viewBox=\"0 0 "u8);
        cursor = Append(cursor, width);
        cursor = Append(cursor, " "u8);
        cursor = Append(cursor, height);
        cursor = Dimensions(Append(cursor, "\"><image"u8), width, height);
        cursor = Append(cursor, " xlink:href=\"data:image/png;base64,"u8);
        return output.Length - cursor.Length;
    }

    /// <summary>Writes the width and height shared by the root and embedded image.</summary>
    /// <param name="output">The remaining space in the header.</param>
    /// <param name="width">The invariant decimal width.</param>
    /// <param name="height">The invariant decimal height.</param>
    /// <returns>The space after both attributes.</returns>
    private static Span<byte> Dimensions(Span<byte> output, scoped ReadOnlySpan<byte> width, scoped ReadOnlySpan<byte> height)
    {
        var cursor = Append(Append(output, " width=\""u8), width);
        cursor = Append(Append(cursor, "\" height=\""u8), height);
        return Append(cursor, "\""u8);
    }

    /// <summary>Copies a header fragment and advances its destination.</summary>
    /// <param name="output">The remaining header buffer.</param>
    /// <param name="bytes">The fragment to append.</param>
    /// <returns>The remaining bytes after the fragment.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Span<byte> Append(Span<byte> output, scoped ReadOnlySpan<byte> bytes)
    {
        bytes.CopyTo(output);
        return output[bytes.Length..];
    }

    /// <summary>Formats one validated raster dimension for the header.</summary>
    /// <param name="dimension">The positive dimension in pixels.</param>
    /// <param name="buffer">The dimension's ten-byte buffer.</param>
    /// <returns>The invariant decimal digit sequence.</returns>
    /// <exception cref="InvalidOperationException">The dimension did not fit the format buffer.</exception>
    private static ReadOnlySpan<byte> Format(int dimension, Span<byte> buffer) =>
        Utf8Formatter.TryFormat(dimension, buffer, out var length) ? buffer[..length] : throw new InvalidOperationException("The SVG dimension does not fit its text buffer.");
}
