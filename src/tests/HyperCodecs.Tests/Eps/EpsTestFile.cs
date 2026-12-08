// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests.Eps;

/// <summary>Builds EPS documents in code and renders them.</summary>
internal static class EpsTestFile
{
    /// <summary>The first line of every encapsulated PostScript document.</summary>
    internal const string Header = "%!PS-Adobe-3.0 EPSF-3.0";

    /// <summary>The opaque black pixel.</summary>
    internal const uint Black = 0xFF000000;

    /// <summary>The opaque white pixel.</summary>
    internal const uint White = 0xFFFFFFFF;

    /// <summary>The opaque red pixel.</summary>
    internal const uint Red = 0xFF0000FF;

    /// <summary>The size of the DOS binary header in bytes.</summary>
    internal const int DosHeaderLength = 30;

    /// <summary>The binary EPS identifier, written big-endian.</summary>
    private const uint DosSignature = 0xC5D0D3C6;

    /// <summary>The byte offset of the DOS checksum field.</summary>
    private const int DosChecksumOffset = 28;

    /// <summary>Joins lines with line feeds and encodes them as ASCII.</summary>
    /// <param name="lines">The text lines.</param>
    /// <returns>The encoded document.</returns>
    internal static byte[] Text(params string[] lines) => Encoding.ASCII.GetBytes(string.Join('\n', lines));

    /// <summary>Builds a document whose bounding box starts at the origin and whose body holds the given lines.</summary>
    /// <param name="width">The bounding box width in points.</param>
    /// <param name="height">The bounding box height in points.</param>
    /// <param name="commands">The drawing lines.</param>
    /// <returns>The encoded document.</returns>
    internal static byte[] Artwork(int width, int height, params string[] commands) =>
        Text([Header, $"%%BoundingBox: 0 0 {width} {height}", "%%EndComments", .. commands, "%%EOF"]);

    /// <summary>Builds a document with a preview and no artwork.</summary>
    /// <param name="width">The preview width.</param>
    /// <param name="height">The preview height.</param>
    /// <param name="depth">The bits in each sample.</param>
    /// <param name="dataLines">The hexadecimal comment lines.</param>
    /// <returns>The encoded document.</returns>
    internal static byte[] Preview(int width, int height, int depth, params string[] dataLines) =>
        Text([Header, $"%%BoundingBox: 0 0 {width} {height}", "%%EndComments", $"%%BeginPreview: {width} {height} {depth} {dataLines.Length}", .. dataLines, "%%EndPreview", "%%EOF"]);

    /// <summary>Renders artwork into a new buffer.</summary>
    /// <param name="source">The document.</param>
    /// <param name="width">The output width.</param>
    /// <param name="height">The output height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The packed RGBA bytes.</returns>
    internal static byte[] Render(byte[] source, int width, int height, CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        EpsImages.Render(source, size, output, cancellationToken);
        return output;
    }

    /// <summary>Reads one pixel.</summary>
    /// <param name="pixels">The packed RGBA bytes.</param>
    /// <param name="width">The raster width.</param>
    /// <param name="column">The column from the left.</param>
    /// <param name="row">The row from the top.</param>
    /// <returns>The little-endian pixel.</returns>
    internal static uint At(byte[] pixels, int width, int column, int row) =>
        BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(((row * width) + column) * ImageSize.PixelBytes));

    /// <summary>Counts the pixels that are not transparent.</summary>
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

    /// <summary>Builds a DOS binary EPS with the six range words written as given.</summary>
    /// <param name="ranges">The PostScript, metafile and TIFF offsets and lengths, in that order.</param>
    /// <param name="length">The total file length.</param>
    /// <param name="checksum">The checksum word, or null to compute the correct one.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] Dos(uint[] ranges, int length, ushort? checksum = null)
    {
        var source = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(source, DosSignature);
        for (var index = 0; index < ranges.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(sizeof(uint) * (index + 1)), ranges[index]);
        }

        if (length < DosHeaderLength)
        {
            return source;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(DosChecksumOffset), checksum ?? Checksum(source));
        return source;
    }

    /// <summary>Builds a DOS binary EPS that holds a PostScript section followed by an optional preview.</summary>
    /// <param name="postScript">The PostScript bytes.</param>
    /// <param name="preview">The preview bytes, possibly empty.</param>
    /// <param name="previewField">The header offset of the preview range word pair.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] DosWithPreview(byte[] postScript, byte[] preview, int previewField)
    {
        var previewStart = DosHeaderLength + postScript.Length;
        var source = Dos([DosHeaderLength, (uint)postScript.Length], previewStart + preview.Length);
        postScript.CopyTo(source, DosHeaderLength);
        preview.CopyTo(source, previewStart);
        if (preview.Length != 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(previewField), (uint)previewStart);
            BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(previewField + sizeof(uint)), (uint)preview.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(DosChecksumOffset), Checksum(source));
        }

        return source;
    }

    /// <summary>Computes the XOR of the header words.</summary>
    /// <param name="source">The file bytes.</param>
    /// <returns>The checksum.</returns>
    private static ushort Checksum(byte[] source)
    {
        ushort checksum = 0;
        for (var offset = 0; offset < DosChecksumOffset; offset += sizeof(ushort))
        {
            checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(source.AsSpan(offset));
        }

        return checksum;
    }
}
