// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>The first directory and its backing seekable source.</summary>
/// <param name="Source">The image-relative range reader.</param>
/// <param name="Header">The TIFF layout.</param>
/// <param name="Buffer">The operation-owned pooled directory bytes.</param>
/// <param name="EntryBytes">The used entry bytes, excluding the count and next pointer.</param>
/// <param name="ScratchBytes">The reserved metadata workspace after the entries.</param>
internal readonly record struct TiffStreamDirectory(TiffStreamSource Source, TiffDirectoryHeader Header, byte[] Buffer, int EntryBytes, int ScratchBytes) : IDisposable
{
    /// <summary>A rental size that holds the header and common small directories.</summary>
    private const int SmallDirectoryBytes = 256;

    /// <summary>Gets the validated directory ranges without exposing unused pooled bytes.</summary>
    internal ReadOnlyMemory<byte> Entries => Buffer.AsMemory(0, EntryBytes);

    /// <summary>Gets scratch for values read separately from the directory.</summary>
    internal Memory<byte> Scratch => Buffer.AsMemory(EntryBytes, ScratchBytes);

    /// <summary>Returns the directory storage after all reads using it have finished.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => ArrayPool<byte>.Shared.Return(Buffer);

    /// <summary>Reads the first directory without reading the image data or intervening bytes.</summary>
    /// <param name="stream">The readable, seekable TIFF stream.</param>
    /// <param name="scratchBytes">Additional bytes to reserve for subsequent field reads.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The first directory.</returns>
    /// <exception cref="InvalidDataException">The directory is missing or is outside the stream.</exception>
    internal static async ValueTask<TiffStreamDirectory> ReadAsync(Stream stream, int scratchBytes, CancellationToken cancellationToken)
    {
        var source = TiffStreamSource.Open(stream);
        var buffer = ArrayPool<byte>.Shared.Rent(SmallDirectoryBytes);
        try
        {
            var scratch = buffer.AsMemory(0, TiffDirectoryReader.BigHeaderSize);
            var header = await ReadHeaderAsync(source, scratch, cancellationToken).ConfigureAwait(false);
            var countOffset = header.FirstDirectoryOffset;
            var headerSize = header.IsBigTiff ? TiffDirectoryReader.BigHeaderSize : TiffDirectoryReader.ClassicHeaderSize;
            if (countOffset < (ulong)headerSize)
            {
                throw new InvalidDataException("The first TIFF directory overlaps the header.");
            }

            await source.ReadAsync(countOffset, scratch[..header.DirectoryCountSize], cancellationToken).ConfigureAwait(false);
            var count = TiffDirectoryReader.ReadEntryCount(scratch.Span, header);
            var offset = countOffset + (ulong)header.DirectoryCountSize;
            var length = count * header.EntrySize;
            source.CheckRange(offset, (ulong)(length + header.OffsetSize));
            if (length + scratchBytes > buffer.Length)
            {
                var larger = ArrayPool<byte>.Shared.Rent(length + scratchBytes);
                ArrayPool<byte>.Shared.Return(buffer);
                buffer = larger;
            }

            await source.ReadAsync(offset, buffer.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
            return new(source, header, buffer, length, scratchBytes);
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
    }

    /// <summary>Reads and bounds the stored width and height.</summary>
    /// <returns>The stored dimensions.</returns>
    internal ImageSize GetSize() => new(GetDimension(TiffStreamTag.Width), GetDimension(TiffStreamTag.Height));

    /// <summary>Finds a field in the directory's tag-ordered table.</summary>
    /// <param name="tag">The TIFF tag number.</param>
    /// <returns>The field when present; otherwise, null.</returns>
    internal TiffStreamField? FindField(TiffStreamTag tag)
    {
        var left = 0;
        var entries = Entries.Span;
        var right = (entries.Length / Header.EntrySize) - 1;
        while (left <= right)
        {
            var middle = left + ((right - left) >> 1);
            var offset = middle * Header.EntrySize;
            var entry = TiffDirectoryReader.ReadEntry(entries.Slice(offset, Header.EntrySize), Header);
            if (entry.Tag == (ushort)tag)
            {
                return new(entry, offset + Header.EntrySize - Header.OffsetSize);
            }

            if (entry.Tag < (ushort)tag)
            {
                left = middle + 1;
            }
            else
            {
                right = middle - 1;
            }
        }

        return null;
    }

    /// <summary>Reads a single integer field or the TIFF default when omitted.</summary>
    /// <param name="tag">The TIFF tag number.</param>
    /// <param name="defaultValue">The value to use when a field is not present.</param>
    /// <returns>The integer stored inline.</returns>
    /// <exception cref="InvalidDataException">The field is not a scalar.</exception>
    internal ulong GetScalar(TiffStreamTag tag, ulong defaultValue)
    {
        if (FindField(tag) is not { } field)
        {
            return defaultValue;
        }

        if (field.Entry.Count != 1 || TiffDirectoryReader.ValueLength(Header, field.Entry) > Header.OffsetSize)
        {
            throw new InvalidDataException("The TIFF tag requires one inline value.");
        }

        return TiffDirectoryReader.ReadUnsigned(Entries.Span[field.InlineOffset..], Header, field.Entry.FieldType);
    }

    /// <summary>Reads one integer from an inline or referenced tag array.</summary>
    /// <param name="field">The parsed array field.</param>
    /// <param name="index">The zero-based element index, validated with the layout.</param>
    /// <param name="scratch">Space for one out-of-line value.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The integer value in the array.</returns>
    internal async ValueTask<ulong> ReadElementAsync(
        TiffStreamField field,
        int index,
        Memory<byte> scratch,
        CancellationToken cancellationToken)
    {
        var entry = field.Entry;
        var elementSize = TiffDirectoryReader.ElementSize(entry.FieldType);
        var valueLength = TiffDirectoryReader.ValueLength(Header, entry);
        var elementOffset = index * elementSize;
        if (valueLength <= Header.OffsetSize)
        {
            return TiffDirectoryReader.ReadUnsigned(Entries.Span[(field.InlineOffset + elementOffset)..], Header, entry.FieldType);
        }

        Source.CheckRange(entry.ValueOrOffset, (ulong)valueLength);
        await Source.ReadAsync(entry.ValueOrOffset + (ulong)elementOffset, scratch[..elementSize], cancellationToken).ConfigureAwait(false);
        return TiffDirectoryReader.ReadUnsigned(scratch.Span, Header, entry.FieldType);
    }

    /// <summary>Reads an optional typed field into bounded storage or returns its inline bytes.</summary>
    /// <param name="tag">The file field identifier.</param>
    /// <param name="type">The expected TIFF field type.</param>
    /// <param name="destination">The exact storage needed when present.</param>
    /// <param name="cancellationToken">Cancels the metadata read.</param>
    /// <returns>The encoded field bytes, or empty when omitted.</returns>
    /// <exception cref="InvalidDataException">The field has the wrong type or value count.</exception>
    internal async ValueTask<ReadOnlyMemory<byte>> ReadValuesAsync(
        TiffStreamTag tag,
        TiffFieldType type,
        Memory<byte> destination,
        CancellationToken cancellationToken)
    {
        if (FindField(tag) is not { } field)
        {
            return default;
        }

        if (field.Entry.FieldType != type || TiffDirectoryReader.ValueLength(Header, field.Entry) != destination.Length)
        {
            throw new InvalidDataException("A TIFF field has an unexpected type or value count.");
        }

        if (destination.Length <= Header.OffsetSize)
        {
            return Entries.Slice(field.InlineOffset, destination.Length);
        }

        await Source.ReadAsync(field.Entry.ValueOrOffset, destination, cancellationToken).ConfigureAwait(false);
        return destination;
    }

    /// <summary>Reads a classic or BigTIFF header using only its actual header bytes.</summary>
    /// <param name="source">The image-relative source.</param>
    /// <param name="scratch">Space for a BigTIFF header.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The parsed TIFF header.</returns>
    private static async ValueTask<TiffDirectoryHeader> ReadHeaderAsync(
        TiffStreamSource source,
        Memory<byte> scratch,
        CancellationToken cancellationToken)
    {
        await source.ReadAsync(0, scratch[..TiffDirectoryReader.ClassicHeaderSize], cancellationToken).ConfigureAwait(false);
        if (TiffDirectoryReader.MatchesBigTiff(scratch.Span))
        {
            await source.ReadAsync(TiffDirectoryReader.ClassicHeaderSize, scratch[TiffDirectoryReader.ClassicHeaderSize..], cancellationToken)
                .ConfigureAwait(false);
        }

        return TiffDirectoryReader.ReadHeader(scratch.Span);
    }

    /// <summary>Reads a dimension small enough to represent in the output API.</summary>
    /// <param name="tag">The width or height tag.</param>
    /// <returns>The nonzero dimension.</returns>
    /// <exception cref="InvalidDataException">The dimension is missing or outside the supported range.</exception>
    private int GetDimension(TiffStreamTag tag)
    {
        var value = GetScalar(tag, 0);
        return value is > 0 and <= int.MaxValue ? (int)value : throw new InvalidDataException("Invalid TIFF image dimensions.");
    }
}
