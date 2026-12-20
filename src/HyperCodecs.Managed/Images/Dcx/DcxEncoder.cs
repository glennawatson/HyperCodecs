// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Pcx;

namespace HyperCodecs.Images.Dcx;

/// <summary>Writes a DCX directory followed by intact PCX files.</summary>
internal static class DcxEncoder
{
    /// <summary>The largest buffer request for copying page bytes.</summary>
    private const int PageChunkBytes = 16 * 1024;

    /// <summary>Writes a fixed-length directory and copies pre-encoded PCX pages in order.</summary>
    /// <param name="pages">The complete PCX files to wrap.</param>
    /// <param name="destination">The writer receiving the DCX file.</param>
    /// <param name="cancellationToken">Cancels validation or writing.</param>
    internal static void Encode(ReadOnlySpan<ReadOnlyMemory<byte>> pages, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfZero(pages.Length, nameof(pages));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pages.Length, DcxPageTable.MaximumEntries, nameof(pages));
        cancellationToken.ThrowIfCancellationRequested();

        ValidatePages(pages, cancellationToken);
        WriteHeader(pages, destination, cancellationToken);
        foreach (var page in pages)
        {
            WritePage(page.Span, destination, cancellationToken);
        }
    }

    /// <summary>Writes a single-page DCX from straight RGBA8 pixels, discarding alpha.</summary>
    /// <param name="pixels">The top-down RGBA8 raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    internal static void EncodeSinglePage(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        PcxEncoder.ValidateInput(pixels, size, cancellationToken);
        var entries = StartDirectory(destination);
        BinaryPrimitives.WriteUInt32LittleEndian(entries, DcxPageTable.MaximumHeaderBytes);
        entries[sizeof(uint)..].Clear();
        destination.Advance(DcxPageTable.MaximumHeaderBytes);
        PcxEncoder.Write(pixels, size, destination, cancellationToken);
    }

    /// <summary>Checks each page header and offset before requesting output space.</summary>
    /// <param name="pages">The complete PCX files to wrap.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <exception cref="InvalidDataException">A page has no bytes after its fixed PCX header or its header is invalid.</exception>
    private static void ValidatePages(ReadOnlySpan<ReadOnlyMemory<byte>> pages, CancellationToken cancellationToken)
    {
        var offset = (ulong)DcxPageTable.MaximumHeaderBytes;
        foreach (var page in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, uint.MaxValue, nameof(pages));
            if (page.Length <= PcxHeader.Length)
            {
                throw new InvalidDataException("A DCX page must contain a PCX header and payload.");
            }

            _ = PcxHeader.Read(page.Span, cancellationToken);
            offset += (uint)page.Length;
        }
    }

    /// <summary>Writes validated offsets relative to the start of the DCX file.</summary>
    /// <param name="pages">The validated PCX files.</param>
    /// <param name="destination">The writer receiving the DCX file.</param>
    /// <param name="cancellationToken">Cancels header writing.</param>
    private static void WriteHeader(ReadOnlySpan<ReadOnlyMemory<byte>> pages, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entries = StartDirectory(destination);
        var offset = (ulong)DcxPageTable.MaximumHeaderBytes;
        foreach (var page in pages)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(entries, (uint)offset);
            offset += (uint)page.Length;
            entries = entries[sizeof(uint)..];
        }

        entries.Clear();
        destination.Advance(DcxPageTable.MaximumHeaderBytes);
    }

    /// <summary>Writes the file signature and reserves the fixed-length page table.</summary>
    /// <param name="destination">The output writer.</param>
    /// <returns>The entries following the signature.</returns>
    private static Span<byte> StartDirectory(IBufferWriter<byte> destination)
    {
        var header = destination.GetSpan(DcxPageTable.MaximumHeaderBytes)[..DcxPageTable.MaximumHeaderBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(header, DcxPageTable.Signature);
        return header[sizeof(uint)..];
    }

    /// <summary>Copies a PCX file in bounded chunks without requesting a page-sized output buffer.</summary>
    /// <param name="page">The complete PCX file, including its palette if present.</param>
    /// <param name="destination">The writer receiving the DCX file.</param>
    /// <param name="cancellationToken">Cancels copying between chunks.</param>
    private static void WritePage(ReadOnlySpan<byte> page, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!page.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(page.Length, PageChunkBytes);
            destination.Write(page[..length]);
            page = page[length..];
        }
    }
}
