// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Djvu;

/// <summary>Locates DjVu pages using their outer IFF forms and bundled directory offsets.</summary>
internal static class DjvuContainer
{
    /// <summary>The leading AT&amp;T signature length.</summary>
    private const int SignatureLength = sizeof(uint);

    /// <summary>The FORM chunk identifier.</summary>
    private const uint Form = 0x464F524D;

    /// <summary>The DJVU single-page form type.</summary>
    private const uint Page = 0x444A5655;

    /// <summary>The DJVM multipage form type.</summary>
    private const uint Document = 0x444A564D;

    /// <summary>The DIRM directory chunk identifier.</summary>
    private const uint Directory = 0x4449524D;

    /// <summary>The flag identifying a bundled directory.</summary>
    private const byte Bundled = 0x80;

    /// <summary>The version field of the directory header.</summary>
    private const byte VersionMask = 0x7F;

    /// <summary>The directory header length before its offset table.</summary>
    private const int DirectoryHeaderLength = 1 + sizeof(ushort);

    /// <summary>The index value used to count all pages rather than return a selected page.</summary>
    private const int CountPages = -1;

    /// <summary>Checks the DjVu file signature.</summary>
    /// <param name="source">The beginning of the encoded document.</param>
    /// <returns>Whether the DjVu signature matches.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => source.StartsWith("AT&T"u8);

    /// <summary>Counts page forms, excluding thumbnails and shared resources.</summary>
    /// <param name="source">The complete encoded document.</param>
    /// <param name="cancellationToken">Cancels traversal of the directory.</param>
    /// <returns>The number of pages in directory order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetPageCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        FindPage(source, CountPages, cancellationToken).Count;

    /// <summary>Locates a single page form.</summary>
    /// <param name="source">The complete encoded document.</param>
    /// <param name="pageIndex">The zero-based page number in directory order.</param>
    /// <param name="cancellationToken">Cancels traversal of the directory.</param>
    /// <returns>The selected page form.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index is negative or does not identify a page.</exception>
    internal static DjvuChunk GetPage(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        var selection = FindPage(source, pageIndex, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, selection.Count);
        return selection.Page;
    }

    /// <summary>Visits pages in directory order until the requested page is reached.</summary>
    /// <param name="source">The complete encoded document.</param>
    /// <param name="pageIndex">The requested page, or -1 to count the pages.</param>
    /// <param name="cancellationToken">Cancels traversal of the directory.</param>
    /// <returns>The selection or the number of visited pages.</returns>
    /// <exception cref="NotSupportedException">The outer form is not a page or a document.</exception>
    private static DjvuPageSelection FindPage(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var form = ReadOuterForm(source);
        return form.ReadFormType(source) switch
        {
            Page => new(pageIndex == 0 ? form : default, 1),
            Document => FindBundledPage(source[..form.End], form, pageIndex, cancellationToken),
            _ => throw new NotSupportedException("The DjVu outer form is not a page or a document."),
        };
    }

    /// <summary>Validates the outer wrapper and its optional final alignment byte.</summary>
    /// <param name="source">The complete encoded document.</param>
    /// <returns>The outer form.</returns>
    /// <exception cref="InvalidDataException">The signature, form header, or alignment is invalid.</exception>
    private static DjvuChunk ReadOuterForm(ReadOnlySpan<byte> source)
    {
        if (!Matches(source))
        {
            throw new InvalidDataException("The DjVu signature is missing.");
        }

        var form = DjvuChunk.Read(source, SignatureLength);
        if (form.Identifier != Form || form.GetNextOffset(source) != source.Length)
        {
            throw new InvalidDataException("The DjVu document must contain exactly one outer form.");
        }

        return form;
    }

    /// <summary>Scans the uncompressed component offsets in a version 1 bundled directory.</summary>
    /// <param name="source">The document truncated to the outer form.</param>
    /// <param name="form">The document form.</param>
    /// <param name="pageIndex">The requested page, or -1 to count the pages.</param>
    /// <param name="cancellationToken">Cancels traversal of the directory.</param>
    /// <returns>The selection or the number of visited pages.</returns>
    private static DjvuPageSelection FindBundledPage(ReadOnlySpan<byte> source, DjvuChunk form, int pageIndex, CancellationToken cancellationToken)
    {
        var directory = DjvuChunk.Read(source, form.Offset + sizeof(uint));
        var offsets = ReadDirectoryOffsets(source, directory);
        var firstComponent = directory.GetNextOffset(source);
        var count = 0;
        for (var index = 0; index < offsets.Length; index += sizeof(uint))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var component = ReadComponent(source, firstComponent, BinaryPrimitives.ReadUInt32BigEndian(offsets[index..]));
            if (component.ReadFormType(source) != Page)
            {
                continue;
            }

            if (count == pageIndex)
            {
                return new(component, count + 1);
            }

            count++;
        }

        return new(default, count);
    }

    /// <summary>Validates the directory header and extracts its offset table.</summary>
    /// <param name="source">The complete containing form.</param>
    /// <param name="directory">Its first chunk.</param>
    /// <returns>The component offsets in document order.</returns>
    /// <exception cref="InvalidDataException">The directory header or offset table is truncated, or the directory is absent.</exception>
    /// <exception cref="NotSupportedException">The directory is not version 1 or is not bundled.</exception>
    private static ReadOnlySpan<byte> ReadDirectoryOffsets(ReadOnlySpan<byte> source, DjvuChunk directory)
    {
        if (directory.Identifier != Directory || directory.Length < DirectoryHeaderLength)
        {
            throw new InvalidDataException("The DjVu document directory is missing or truncated.");
        }

        var payload = source.Slice(directory.Offset, directory.Length);
        if ((payload[0] & Bundled) == 0 || (payload[0] & VersionMask) != 1)
        {
            throw new NotSupportedException("Only version 1 bundled DjVu directories are supported.");
        }

        var offsetLength = BinaryPrimitives.ReadUInt16BigEndian(payload[1..]) * sizeof(uint);
        if (offsetLength > payload.Length - DirectoryHeaderLength)
        {
            throw new InvalidDataException("The DjVu component offset table is truncated.");
        }

        return payload.Slice(DirectoryHeaderLength, offsetLength);
    }

    /// <summary>Reads an aligned, in-bounds bundled component form.</summary>
    /// <param name="source">The complete containing form.</param>
    /// <param name="firstComponent">The earliest permitted component offset.</param>
    /// <param name="offset">An absolute offset from the directory.</param>
    /// <returns>The bundled component.</returns>
    /// <exception cref="InvalidDataException">The component offset is invalid or does not point to a form.</exception>
    private static DjvuChunk ReadComponent(ReadOnlySpan<byte> source, int firstComponent, uint offset)
    {
        if ((offset & 1) != 0 || offset < firstComponent || offset > source.Length)
        {
            throw new InvalidDataException("The DjVu component offset is outside the document or unaligned.");
        }

        var chunk = DjvuChunk.Read(source, (int)offset);
        return chunk.Identifier == Form ? chunk : throw new InvalidDataException("The DjVu component is not a form.");
    }

    /// <summary>A matching page and the number of pages visited.</summary>
    /// <param name="Page">The selected page when found.</param>
    /// <param name="Count">The number of pages scanned.</param>
    private readonly record struct DjvuPageSelection(DjvuChunk Page, int Count);
}
