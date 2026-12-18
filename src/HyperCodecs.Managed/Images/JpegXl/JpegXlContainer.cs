// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads the codestream boxes defined by ISO/IEC 18181-2.</summary>
internal static class JpegXlContainer
{
    /// <summary>A complete codestream box.</summary>
    private const uint Full = 0x6A786C63;

    /// <summary>A partial codestream box.</summary>
    private const uint Partial = 0x6A786C70;

    /// <summary>The required file type box.</summary>
    private const uint FileType = 0x66747970;

    /// <summary>The bit marking the last partial box.</summary>
    private const uint FinalPart = 0x80000000;

    /// <summary>Gets the first two bytes of a bare JPEG XL codestream.</summary>
    private static ReadOnlySpan<byte> CodestreamSignature => [0xFF, 0x0A];

    /// <summary>Gets the complete JPEG XL signature box.</summary>
    private static ReadOnlySpan<byte> FileSignature => [0, 0, 0, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    /// <summary>Checks whether an input begins with a JPEG XL signature.</summary>
    /// <param name="source">The input bytes.</param>
    /// <returns>Whether the input has a recognised signature.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.StartsWith(CodestreamSignature) || source.StartsWith(FileSignature);

    /// <summary>Finds the codestream and optionally copies bytes from partial boxes.</summary>
    /// <param name="source">The encoded input.</param>
    /// <param name="prefix">The destination for a prefix of the split codestream.</param>
    /// <param name="cancellationToken">Cancels container parsing.</param>
    /// <returns>The codestream location and length.</returns>
    /// <exception cref="InvalidDataException">The container lacks a complete codestream.</exception>
    internal static JpegXlContainerData Read(ReadOnlySpan<byte> source, Span<byte> prefix, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return source.StartsWith(CodestreamSignature) ? new(0, source.Length) : ReadBoxes(source, prefix, cancellationToken);
    }

    /// <summary>Validates the file type and scans the codestream boxes.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="prefix">The output for split codestream bytes.</param>
    /// <param name="cancellationToken">Cancels container parsing.</param>
    /// <returns>The codestream location and length.</returns>
    /// <exception cref="InvalidDataException">The container framing is invalid.</exception>
    private static JpegXlContainerData ReadBoxes(ReadOnlySpan<byte> source, Span<byte> prefix, CancellationToken cancellationToken)
    {
        var position = ReadFileType(source);
        var result = new JpegXlContainerData(-1, 0);
        var nextPart = 0U;
        var final = false;
        while (position < source.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var box = ReadBox(source, ref position);
            if (box.Type == Full)
            {
                if (final || nextPart != 0)
                {
                    throw new InvalidDataException("The JPEG XL file contains conflicting codestream boxes.");
                }

                result = new(box.Start, box.Length);
                final = true;
                continue;
            }

            if (box.Type != Partial)
            {
                continue;
            }

            var data = source.Slice(box.Start, box.Length);
            final = ReadPart(data, nextPart, final, result.Length, prefix);
            result = new(-1, result.Length + data.Length - sizeof(uint));
            nextPart++;
        }

        if (!final || result.Length == 0)
        {
            throw new InvalidDataException("The JPEG XL file lacks a complete codestream.");
        }

        return result;
    }

    /// <summary>Validates the file type box from ISO/IEC 18181-2:2026 clause 9.2.</summary>
    /// <param name="source">The encoded file.</param>
    /// <returns>The offset of the next box.</returns>
    /// <exception cref="InvalidDataException">The file type is not JPEG XL.</exception>
    private static int ReadFileType(ReadOnlySpan<byte> source)
    {
        var position = FileSignature.Length;
        var fileType = ReadBox(source, ref position);
        if (fileType.Type != FileType || fileType.Length < sizeof(ulong) || !source.Slice(fileType.Start, sizeof(uint)).SequenceEqual("jxl "u8))
        {
            throw new InvalidDataException("Invalid JPEG XL file type.");
        }

        return position;
    }

    /// <summary>Validates a partial codestream box under ISO/IEC 18181-2:2026 clause 9.10.</summary>
    /// <param name="data">The box contents.</param>
    /// <param name="nextPart">The required part index.</param>
    /// <param name="final">Whether the codestream is already complete.</param>
    /// <param name="written">The logical codestream offset of this part.</param>
    /// <param name="prefix">The output for split codestream bytes.</param>
    /// <returns>Whether this is the final part.</returns>
    /// <exception cref="InvalidDataException">The part header or order is invalid.</exception>
    private static bool ReadPart(ReadOnlySpan<byte> data, uint nextPart, bool final, int written, Span<byte> prefix)
    {
        if (final || data.Length < sizeof(uint))
        {
            throw new InvalidDataException("Invalid JPEG XL partial codestream box.");
        }

        var index = BinaryPrimitives.ReadUInt32BigEndian(data);
        if ((index & ~FinalPart) != nextPart)
        {
            throw new InvalidDataException("JPEG XL partial codestream boxes are out of order.");
        }

        if (written < prefix.Length)
        {
            var count = Math.Min(data.Length - sizeof(uint), prefix.Length - written);
            data.Slice(sizeof(uint), count).CopyTo(prefix[written..]);
        }

        return (index & FinalPart) != 0;
    }

    /// <summary>Reads one box header from ISO/IEC 18181-2:2026 clause 8.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="position">The start of the box, advanced to the next box.</param>
    /// <returns>The box type and bounds.</returns>
    /// <exception cref="InvalidDataException">The box header or declared size is invalid.</exception>
    private static Box ReadBox(ReadOnlySpan<byte> source, ref int position)
    {
        var data = source[position..];
        var header = sizeof(ulong);
        if (data.Length < header)
        {
            throw new InvalidDataException("Truncated JPEG XL box header.");
        }

        ulong size = BinaryPrimitives.ReadUInt32BigEndian(data);
        var type = BinaryPrimitives.ReadUInt32BigEndian(data[sizeof(uint)..]);
        if (size == 1)
        {
            header += sizeof(ulong);
            if (data.Length < header)
            {
                throw new InvalidDataException("Truncated extended JPEG XL box header.");
            }

            size = BinaryPrimitives.ReadUInt64BigEndian(data[sizeof(ulong)..]);
        }
        else if (size == 0)
        {
            size = (uint)data.Length;
        }

        if (size < (ulong)header || size > (ulong)data.Length)
        {
            throw new InvalidDataException("Invalid JPEG XL box size.");
        }

        var box = new Box(type, position + header, (int)size - header);
        position += (int)size;
        return box;
    }

    /// <summary>The type and payload bounds of a file box.</summary>
    /// <param name="Type">The four-byte box identifier.</param>
    /// <param name="Start">The payload offset.</param>
    /// <param name="Length">The payload length.</param>
    private readonly record struct Box(uint Type, int Start, int Length);
}
