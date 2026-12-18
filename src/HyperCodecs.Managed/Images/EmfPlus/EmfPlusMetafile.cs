// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Extracts EMF+ records from the enclosing EMF file.</summary>
internal static class EmfPlusMetafile
{
    /// <summary>The base EMF header size, before any extensions.</summary>
    private const int HeaderBytes = 88;

    /// <summary>The type and length fields preceding an EMF record.</summary>
    private const int EmfRecordHeaderBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The byte count of the minimum EMR_EOF record.</summary>
    private const int EndRecordBytes = 20;

    /// <summary>The offset of the EMF signature from the start of the file.</summary>
    private const int SignatureOffset = 40;

    /// <summary>The offset of the EMF file length from the start of the file.</summary>
    private const int FileLengthOffset = 48;

    /// <summary>The offset of the inclusive device bounds.</summary>
    private const int BoundsOffset = EmfRecordHeaderBytes;

    /// <summary>The EMF signature, stored as a little-endian integer.</summary>
    private const uint EmfSignature = 0x464D4520;

    /// <summary>The EMR_HEADER record type.</summary>
    private const uint EmfHeader = 1;

    /// <summary>The EMR_EOF record type.</summary>
    private const uint EmfEndOfFile = 14;

    /// <summary>The EMR_COMMENT record type.</summary>
    private const uint EmfComment = 70;

    /// <summary>The identifier that distinguishes EMF+ comments from other EMF comments.</summary>
    private const uint EmfPlusIdentifier = 0x2B464D45;

    /// <summary>Validates EMF record bounds and renders the embedded EMF+ layer.</summary>
    /// <param name="source">The enclosing EMF file.</param>
    /// <param name="size">The output viewport.</param>
    /// <param name="destination">The packed RGBA8 output.</param>
    /// <param name="cancellationToken">Cancels parsing and drawing.</param>
    /// <exception cref="InvalidDataException">The input has an invalid record sequence.</exception>
    /// <exception cref="NotSupportedException">The EMF file has no EMF+ header.</exception>
    internal static void Render(ReadOnlySpan<byte> source, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        var headerLength = ReadHeaderLength(source);
        var records = source[headerLength..];
        var headerComment = ReadRecord(ref records);
        var firstPayload = ReadPlusComment(headerComment);
        if (firstPayload.IsEmpty)
        {
            throw new NotSupportedException("This EMF file does not begin with an EMF+ comment.");
        }

        Span<ulong> brushes = stackalloc ulong[EmfPlusGraphics.ObjectCount];
        Span<EmfPlusRasterObject> rasterObjects = stackalloc EmfPlusRasterObject[EmfPlusGraphics.ObjectCount];
        brushes.Clear();
        rasterObjects.Clear();
        var surface = new EmfPlusSurface(MemoryMarshal.Cast<byte, uint>(destination), size, CreateViewport(source, size));
        var graphics = new EmfPlusGraphics(surface, brushes, rasterObjects, source);
        graphics.ReadHeader(ref firstPayload);
        surface.Clear(0, cancellationToken);
        graphics.Play(firstPayload, cancellationToken);
        PlayRecords(records, ref graphics, cancellationToken);
    }

    /// <summary>Processes outer records through the end of the metafile.</summary>
    /// <param name="records">The remaining EMF records.</param>
    /// <param name="graphics">The active EMF+ playback state.</param>
    /// <param name="cancellationToken">Cancels playback.</param>
    /// <exception cref="InvalidDataException">An end marker is missing or misplaced.</exception>
    private static void PlayRecords(ReadOnlySpan<byte> records, scoped ref EmfPlusGraphics graphics, CancellationToken cancellationToken)
    {
        while (!records.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = ReadRecord(ref records);
            if (BinaryPrimitives.ReadUInt32LittleEndian(record) == EmfEndOfFile)
            {
                if (record.Length < EndRecordBytes || !records.IsEmpty || !graphics.Finished)
                {
                    throw new InvalidDataException("The EMF or EMF+ layer has an invalid end marker.");
                }

                return;
            }

            graphics.Play(ReadPlusComment(record), cancellationToken);
        }

        throw new InvalidDataException("The EMF end marker is missing.");
    }

    /// <summary>Validates the EMF signature and its header and file lengths.</summary>
    /// <param name="source">The enclosing EMF file.</param>
    /// <returns>The EMF header length.</returns>
    /// <exception cref="InvalidDataException">The EMF header is invalid.</exception>
    private static int ReadHeaderLength(ReadOnlySpan<byte> source)
    {
        if (source.Length < HeaderBytes || BinaryPrimitives.ReadUInt32LittleEndian(source) != EmfHeader
            || BinaryPrimitives.ReadUInt32LittleEndian(source[SignatureOffset..]) != EmfSignature
            || BinaryPrimitives.ReadUInt32LittleEndian(source[FileLengthOffset..]) != (uint)source.Length)
        {
            throw new InvalidDataException("The EMF file header is invalid.");
        }

        var length = ReadRecord(ref source).Length;
        return length >= HeaderBytes
            ? length
            : throw new InvalidDataException("The EMF header record is truncated.");
    }

    /// <summary>Maps the inclusive EMF device bounds onto the destination viewport.</summary>
    /// <param name="source">The validated EMF header.</param>
    /// <param name="size">The destination viewport.</param>
    /// <returns>The device-to-output transform.</returns>
    /// <exception cref="InvalidDataException">The EMF bounds are empty.</exception>
    private static Matrix3x2 CreateViewport(ReadOnlySpan<byte> source, ImageSize size)
    {
        var bounds = source[BoundsOffset..];
        var left = BinaryPrimitives.ReadInt32LittleEndian(bounds);
        var top = BinaryPrimitives.ReadInt32LittleEndian(bounds[sizeof(int)..]);
        var right = BinaryPrimitives.ReadInt32LittleEndian(bounds[(sizeof(int) + sizeof(int))..]);
        var bottom = BinaryPrimitives.ReadInt32LittleEndian(bounds[(sizeof(int) + sizeof(int) + sizeof(int))..]);
        var width = (long)right - left + 1;
        var height = (long)bottom - top + 1;
        if (width <= 0 || height <= 0)
        {
            throw new InvalidDataException("The EMF device bounds are empty.");
        }

        return Matrix3x2.CreateTranslation(-(float)left, -(float)top)
            * Matrix3x2.CreateScale((float)size.Width / width, (float)size.Height / height);
    }

    /// <summary>Consumes a complete outer record, including its header.</summary>
    /// <param name="source">The unread EMF records.</param>
    /// <returns>The next complete EMF record.</returns>
    /// <exception cref="InvalidDataException">The record header or length is invalid.</exception>
    private static ReadOnlySpan<byte> ReadRecord(ref ReadOnlySpan<byte> source)
    {
        if (source.Length < EmfRecordHeaderBytes)
        {
            throw new InvalidDataException("An EMF record header is truncated.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(source[sizeof(uint)..]);
        if (length < EmfRecordHeaderBytes || length > (uint)source.Length || length % sizeof(uint) != 0)
        {
            throw new InvalidDataException("An EMF record length is invalid.");
        }

        var record = source[..(int)length];
        source = source[(int)length..];
        return record;
    }

    /// <summary>Reads the declared payload of an EMF+ comment, excluding its identifier.</summary>
    /// <param name="record">The complete EMF record.</param>
    /// <returns>The EMF+ records, or an empty span for another EMF record.</returns>
    /// <exception cref="InvalidDataException">An EMF comment length overruns its record.</exception>
    private static ReadOnlySpan<byte> ReadPlusComment(ReadOnlySpan<byte> record)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(record) != EmfComment)
        {
            return [];
        }

        const int dataOffset = EmfRecordHeaderBytes + sizeof(uint);
        if (record.Length < dataOffset)
        {
            throw new InvalidDataException("The EMF comment header is truncated.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(record[EmfRecordHeaderBytes..]);
        var data = record[dataOffset..];
        if (length > (uint)data.Length || (uint)data.Length - length >= sizeof(uint))
        {
            throw new InvalidDataException("The EMF comment payload length is invalid.");
        }

        return length >= sizeof(uint) && BinaryPrimitives.ReadUInt32LittleEndian(data) == EmfPlusIdentifier
            ? data[sizeof(uint)..(int)length]
            : [];
    }
}
