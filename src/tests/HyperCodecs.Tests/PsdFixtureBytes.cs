// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Psd;

namespace HyperCodecs.Tests;

/// <summary>Builds small reference Photoshop documents from explicit composite bytes.</summary>
internal static class PsdFixtureBytes
{
    /// <summary>The exact length of the fixed Photoshop header.</summary>
    private const int HeaderLength = 26;

    /// <summary>The offset of the composite channel count.</summary>
    private const int ChannelOffset = 12;

    /// <summary>The offset of the height field.</summary>
    private const int HeightOffset = 14;

    /// <summary>The offset of the width field.</summary>
    private const int WidthOffset = 18;

    /// <summary>The offset of the depth field.</summary>
    private const int DepthOffset = 22;

    /// <summary>The offset of the colour mode field.</summary>
    private const int ColorOffset = 24;

    /// <summary>Writes the standard file header, sections, and supplied composite bytes.</summary>
    /// <param name="layout">The width, height, channels, depth and colour mode.</param>
    /// <param name="compression">The composite compression.</param>
    /// <param name="pixels">The bytes after the compression field.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>The encoded file.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte[] Make(PsdFixtureLayout layout, PsdCompression compression, ReadOnlySpan<byte> pixels, CancellationToken cancellationToken) =>
        Make(layout, compression, pixels, default, cancellationToken);

    /// <summary>Writes a file with explicit colour data, resources and layer-mask bytes.</summary>
    /// <param name="layout">The width, height, channels, depth and colour mode.</param>
    /// <param name="compression">The composite compression.</param>
    /// <param name="pixels">The bytes after the compression field.</param>
    /// <param name="sections">Optional section bodies.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>The encoded file.</returns>
    internal static byte[] Make(PsdFixtureLayout layout, PsdCompression compression, ReadOnlySpan<byte> pixels, in PsdFixtureSections sections, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var output = new MemoryStream();
        Span<byte> header = stackalloc byte[HeaderLength];
        header.Clear();
        "8BPS"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16BigEndian(header[sizeof(uint)..], layout.Version);
        BinaryPrimitives.WriteUInt16BigEndian(header[ChannelOffset..], layout.Channels);
        BinaryPrimitives.WriteUInt32BigEndian(header[HeightOffset..], layout.Height);
        BinaryPrimitives.WriteUInt32BigEndian(header[WidthOffset..], layout.Width);
        BinaryPrimitives.WriteUInt16BigEndian(header[DepthOffset..], layout.Depth);
        BinaryPrimitives.WriteUInt16BigEndian(header[ColorOffset..], (ushort)layout.Color);
        output.Write(header);
        WriteSection(output, sections.Palette.Span, sizeof(uint), cancellationToken);
        WriteSection(output, sections.Resources.Span, sizeof(uint), cancellationToken);
        WriteSection(output, sections.Layers.Span, layout.Version == 1 ? sizeof(uint) : sizeof(ulong), cancellationToken);
        Span<byte> type = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16BigEndian(type, (ushort)compression);
        output.Write(type);
        output.Write(pixels);
        return output.ToArray();
    }

    /// <summary>Deflates explicitly provided raw or predicted scanlines using the BCL.</summary>
    /// <param name="data">The exact uncompressed bytes to save.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    /// <returns>The zlib stream bytes.</returns>
    internal static async Task<byte[]> ZipAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        await using var output = new MemoryStream();
        await using (var zlib = new ZLibStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            await zlib.WriteAsync(data, cancellationToken);
        }

        return output.ToArray();
    }

    /// <summary>Writes a length-delimited Photoshop section.</summary>
    /// <param name="output">The file being assembled.</param>
    /// <param name="body">The section bytes.</param>
    /// <param name="lengthBytes">The byte width of the length field.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void WriteSection(MemoryStream output, ReadOnlySpan<byte> body, int lengthBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> length = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64BigEndian(length, (ulong)body.Length);
        output.Write(length[^lengthBytes..]);
        output.Write(body);
    }
}
