// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests.Svg;

/// <summary>Builds SVG documents in code and renders them.</summary>
internal static class SvgTestFile
{
    /// <summary>The opaque red pixel.</summary>
    internal const uint Red = 0xFF0000FF;

    /// <summary>The opaque blue pixel.</summary>
    internal const uint Blue = 0xFFFF0000;

    /// <summary>The opaque black pixel.</summary>
    internal const uint Black = 0xFF000000;

    /// <summary>The side of the default canvas.</summary>
    internal const int Side = 16;

    /// <summary>The SVG namespace declaration.</summary>
    private const string Namespace = "xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"";

    /// <summary>Wraps markup in a root element with a view box equal to the canvas.</summary>
    /// <param name="body">The child markup.</param>
    /// <returns>The document text.</returns>
    internal static string Document(string body) => $"<svg {Namespace} width=\"{Side}\" height=\"{Side}\" viewBox=\"0 0 {Side} {Side}\">{body}</svg>";

    /// <summary>Renders markup on the default canvas.</summary>
    /// <param name="body">The child markup of the root.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The packed RGBA bytes.</returns>
    internal static byte[] Render(string body, CancellationToken cancellationToken) => RenderDocument(Document(body), Side, Side, cancellationToken);

    /// <summary>Renders a complete document at a size.</summary>
    /// <param name="document">The document text.</param>
    /// <param name="width">The output width.</param>
    /// <param name="height">The output height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The packed RGBA bytes.</returns>
    internal static byte[] RenderDocument(string document, int width, int height, CancellationToken cancellationToken) =>
        RenderBytes(Encoding.UTF8.GetBytes(document), width, height, cancellationToken);

    /// <summary>Renders encoded bytes at a size.</summary>
    /// <param name="source">The encoded document.</param>
    /// <param name="width">The output width.</param>
    /// <param name="height">The output height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The packed RGBA bytes.</returns>
    internal static byte[] RenderBytes(byte[] source, int width, int height, CancellationToken cancellationToken)
    {
        var pixels = new byte[new ImageSize(width, height).RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(source, new(width, height), pixels, cancellationToken);
        return pixels;
    }

    /// <summary>Compresses text with gzip.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The compressed bytes.</returns>
    internal static byte[] Compress(string text)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(text));
        }

        return output.ToArray();
    }

    /// <summary>Reads one pixel on the default canvas.</summary>
    /// <param name="pixels">The packed RGBA bytes.</param>
    /// <param name="column">The column.</param>
    /// <param name="row">The row.</param>
    /// <returns>The little-endian pixel.</returns>
    internal static uint At(byte[] pixels, int column, int row) => At(pixels, Side, column, row);

    /// <summary>Reads one pixel.</summary>
    /// <param name="pixels">The packed RGBA bytes.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="column">The column.</param>
    /// <param name="row">The row.</param>
    /// <returns>The little-endian pixel.</returns>
    internal static uint At(byte[] pixels, int width, int column, int row) =>
        BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(((row * width) + column) * ImageSize.PixelBytes));

    /// <summary>Counts the pixels that are not fully transparent.</summary>
    /// <param name="pixels">The packed RGBA bytes.</param>
    /// <returns>The number of pixels with any set byte.</returns>
    internal static int Painted(byte[] pixels)
    {
        var count = 0;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(offset)) != 0)
            {
                count++;
            }
        }

        return count;
    }
}
