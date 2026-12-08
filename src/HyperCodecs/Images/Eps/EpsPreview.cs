// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Eps;

/// <summary>An ASCII EPSI grayscale preview.</summary>
/// <param name="Size">The stored grid of samples.</param>
/// <param name="Depth">The bits in each sample.</param>
/// <param name="Data">The preview's hexadecimal data lines.</param>
internal readonly record struct EpsPreview(ImageSize Size, int Depth, EpsRange Data)
{
    /// <summary>The size of a packed hexadecimal digit.</summary>
    private const int BitsPerNibble = 4;

    /// <summary>The size of a packed byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The supported two-bit grayscale preview depth.</summary>
    private const int TwoBits = 2;

    /// <summary>The maximum document structuring conventions comment line length without its terminator.</summary>
    private const int MaximumLineLength = 255;

    /// <summary>The maximum scalar scan length between cancellation checks.</summary>
    private const int BytesPerCheck = 4096;

    /// <summary>The hexadecimal digits accepted in an EPSI comment.</summary>
    private static readonly SearchValues<byte> HexDigits = SearchValues.Create("0123456789ABCDEFabcdef"u8);

    /// <summary>Validates one preview section and advances to the next document structuring conventions line.</summary>
    /// <param name="header">The preview comment arguments.</param>
    /// <param name="remaining">The PostScript starting at the first hex line.</param>
    /// <param name="offset">The offset of the first hex line.</param>
    /// <param name="cancellationToken">Cancels reading preview lines.</param>
    /// <returns>The size and range of the preview.</returns>
    /// <exception cref="InvalidDataException">The preview header or end comment is invalid.</exception>
    internal static EpsPreview Read(scoped ReadOnlySpan<byte> header, ref ReadOnlySpan<byte> remaining, int offset, CancellationToken cancellationToken)
    {
        var size = new ImageSize(EpsText.ReadInteger(ref header), EpsText.ReadInteger(ref header));
        _ = size.RedGreenBlueAlphaByteCount;
        var depth = EpsText.ReadInteger(ref header);
        var lines = EpsText.ReadInteger(ref header);
        if (depth <= 0 || lines <= 0 || !EpsText.TrimStart(header).IsEmpty)
        {
            throw new InvalidDataException("Invalid EPSI preview header.");
        }

        var before = remaining.Length;
        SkipLines(ref remaining, lines, cancellationToken);
        var data = new EpsRange(offset, before - remaining.Length);
        if (!EpsText.ReadLine(ref remaining).TrimEnd(" \t"u8).SequenceEqual("%%EndPreview"u8))
        {
            throw new InvalidDataException("The EPSI preview is missing its end comment.");
        }

        return new(size, depth, data);
    }

    /// <summary>Unpacks grayscale samples, applying the EPSI polarity and bottom-left row order.</summary>
    /// <param name="preview">The validated preview layout.</param>
    /// <param name="source">The validated text preview range.</param>
    /// <param name="destination">The packed top-down RGBA8 output.</param>
    /// <param name="cancellationToken">Cancels preview pixel decoding.</param>
    /// <exception cref="NotSupportedException">The preview sample depth is not supported.</exception>
    /// <exception cref="InvalidDataException">Extra hexadecimal digits follow the preview samples.</exception>
    internal static void Decode(EpsPreview preview, ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        if (preview.Depth is not (1 or TwoBits or BitsPerNibble or BitsPerByte))
        {
            throw new NotSupportedException("The EPSI preview sample depth is not supported.");
        }

        var outputStride = preview.Size.Width * ImageSize.PixelBytes;
        for (var y = preview.Size.Height - 1; y >= 0; y--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = destination.Slice(y * outputStride, outputStride);
            if (preview.Depth == BitsPerByte)
            {
                DecodeGray8(ref source, row, cancellationToken);
            }
            else
            {
                DecodePackedRow(ref source, row, preview.Depth, cancellationToken);
            }
        }

        if (ReadNibble(ref source, cancellationToken) >= 0)
        {
            throw new InvalidDataException("The EPSI preview has excess pixel data.");
        }
    }

    /// <summary>Skips the number of hex comment lines stated by the preview header.</summary>
    /// <param name="remaining">The unconsumed EPS text.</param>
    /// <param name="count">The number of comment lines.</param>
    /// <param name="cancellationToken">Cancels reading preview comments.</param>
    /// <exception cref="InvalidDataException">The expected preview line is missing or invalid.</exception>
    private static void SkipLines(ref ReadOnlySpan<byte> remaining, int count, CancellationToken cancellationToken)
    {
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = EpsText.ReadLine(ref remaining);
            if (line.IsEmpty || line[0] != '%' || line.Length > MaximumLineLength || line.SequenceEqual("%%EndPreview"u8))
            {
                throw new InvalidDataException("Invalid EPSI preview comment line.");
            }
        }
    }

    /// <summary>Reads one byte-aligned EPSI scanline.</summary>
    /// <param name="source">The unconsumed hex text.</param>
    /// <param name="row">The output row.</param>
    /// <param name="depth">The number of bits per preview sample.</param>
    /// <param name="cancellationToken">Cancels preview pixel decoding.</param>
    private static void DecodePackedRow(ref ReadOnlySpan<byte> source, scoped Span<byte> row, int depth, CancellationToken cancellationToken)
    {
        var mask = (1 << depth) - 1;
        var available = 0;
        var packed = 0;
        for (var offset = 0; offset < row.Length; offset += ImageSize.PixelBytes)
        {
            if ((offset & (BytesPerCheck - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (available == 0)
            {
                packed = ReadByte(ref source, cancellationToken);
                available = BitsPerByte;
            }

            available -= depth;
            var gray = byte.MaxValue - ((((packed >> available) & mask) * byte.MaxValue) / mask);
            WriteGray(row[offset..], gray);
        }
    }

    /// <summary>Decodes a row of eight-bit samples using vector blocks and scalar fallback.</summary>
    /// <param name="source">The unconsumed hex text.</param>
    /// <param name="row">The output row.</param>
    /// <param name="cancellationToken">Cancels preview pixel decoding.</param>
    private static void DecodeGray8(ref ReadOnlySpan<byte> source, scoped Span<byte> row, CancellationToken cancellationToken)
    {
        const int BlockSize = EpsGray8.PixelsPerBlock * ImageSize.PixelBytes;
        for (var offset = 0; offset < row.Length;)
        {
            if ((offset & (BytesPerCheck - 1)) < BlockSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (offset <= row.Length - BlockSize && EpsGray8.TryDecode(ref source, row[offset..]))
            {
                offset += BlockSize;
                continue;
            }

            WriteGray(row[offset..], byte.MaxValue - ReadByte(ref source, cancellationToken));
            offset += ImageSize.PixelBytes;
        }
    }

    /// <summary>Stores an opaque grayscale sample in packed RGBA8 order.</summary>
    /// <param name="destination">The packed pixel location.</param>
    /// <param name="gray">The grayscale value.</param>
    private static void WriteGray(Span<byte> destination, int gray)
    {
        const uint GrayMultiplier = 0x00010101;
        const uint AlphaMask = 0xFF000000;
        BinaryPrimitives.WriteUInt32LittleEndian(destination, ((uint)gray * GrayMultiplier) | AlphaMask);
    }

    /// <summary>Reads a complete hexadecimal byte.</summary>
    /// <param name="source">The unconsumed hex text.</param>
    /// <param name="cancellationToken">Cancels long scans across non-hexadecimal text.</param>
    /// <returns>The packed sample byte.</returns>
    /// <exception cref="InvalidDataException">The next complete byte is missing.</exception>
    private static int ReadByte(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var high = ReadNibble(ref source, cancellationToken);
        var low = ReadNibble(ref source, cancellationToken);
        return (high | low) < 0
            ? throw new InvalidDataException("Truncated EPSI sample data.")
            : (high << BitsPerNibble) | low;
    }

    /// <summary>Reads a hexadecimal digit, ignoring non-hexadecimal characters.</summary>
    /// <param name="source">The unconsumed hex text.</param>
    /// <param name="cancellationToken">Cancels long scans across non-hexadecimal text.</param>
    /// <returns>The digit value or -1 at the end of the preview.</returns>
    private static int ReadNibble(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            var nibble = ToNibble(source[0]);
            if (nibble >= 0)
            {
                source = source[1..];
                return nibble;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(BytesPerCheck, source.Length);
            var next = source[..length].IndexOfAny(HexDigits);
            source = source[(next < 0 ? length : next)..];
        }

        return -1;
    }

    /// <summary>Maps one ASCII hexadecimal digit to its numeric value.</summary>
    /// <param name="value">The candidate text byte.</param>
    /// <returns>The digit value or -1 for non-hexadecimal text.</returns>
    private static int ToNibble(byte value)
    {
        const int CaseBit = 0x20;
        const int AlphabetOffset = 10;
        if (value is >= (byte)'0' and <= (byte)'9')
        {
            return value - '0';
        }

        var lower = value | CaseBit;
        return lower is >= 'a' and <= 'f' ? lower - 'a' + AlphabetOffset : -1;
    }
}
