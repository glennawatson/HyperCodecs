// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Compat;
using HyperCodecs.Compression;
using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Images.Tiff;

/// <summary>Expands one independently coded TIFF strip or tile into packed samples.</summary>
internal static class TiffCompression
{
    /// <summary>TIFF's no-compression identifier.</summary>
    internal const uint Uncompressed = 1;

    /// <summary>The segmented JPEG encoding defined by TIFF Technical Note 2.</summary>
    internal const uint Jpeg = 7;

    /// <summary>The LibTIFF extension identifying Zstandard-compressed segments.</summary>
    internal const uint Zstandard = (uint)TiffEncodingCompression.Zstandard;

    /// <summary>The CCITT modified Huffman compression identifier.</summary>
    private const uint Huffman = 2;

    /// <summary>The CCITT T.4 compression identifier.</summary>
    private const uint Group3 = 3;

    /// <summary>The CCITT T.6 compression identifier.</summary>
    private const uint Group4 = 4;

    /// <summary>The TIFF 6.0 LZW compression identifier.</summary>
    private const uint Lzw = 5;

    /// <summary>The TIFF Deflate compression identifier.</summary>
    private const uint Deflate = 8;

    /// <summary>The legacy Adobe Deflate identifier.</summary>
    private const uint AdobeDeflate = 32_946;

    /// <summary>The TIFF 6.0 PackBits identifier.</summary>
    private const uint PackBits = 32_773;

    /// <summary>T4Options selects mixed one- and two-dimensional coding with bit zero.</summary>
    private const uint TwoDimensional = 1;

    /// <summary>The option bit for uncompressed fax data.</summary>
    private const uint FaxUncompressed = 0x02;

    /// <summary>T4Options indicates fill before EOL with bit two.</summary>
    private const uint AlignedEndOfLine = 0x04;

    /// <summary>The set of assigned T4Options bits in TIFF 6.0 section 11.</summary>
    private const uint T4Mask = TwoDimensional | FaxUncompressed | AlignedEndOfLine;

    /// <summary>Checks whether the compression uses one of the three CCITT codecs.</summary>
    /// <param name="compression">The TIFF compression code.</param>
    /// <returns>Whether the compressed data is CCITT fax.</returns>
    internal static bool IsFax(uint compression) => compression is Huffman or Group3 or Group4;

    /// <summary>Checks whether strips or tiles carry independent zlib members.</summary>
    /// <param name="compression">The TIFF compression code.</param>
    /// <returns>True for either TIFF Deflate identifier.</returns>
    internal static bool IsDeflate(uint compression) => compression is Deflate or AdobeDeflate;

    /// <summary>Checks whether the compression code can expand directly to packed sample bytes.</summary>
    /// <param name="compression">The TIFF compression code.</param>
    /// <returns>Whether the compressed data can be decoded.</returns>
    internal static bool IsPackedSampleCompression(uint compression) =>
        compression is Uncompressed or Lzw or PackBits or Deflate or AdobeDeflate or Zstandard;

    /// <summary>Validates shared strip and tile compression metadata for the memory and seekable readers.</summary>
    /// <param name="compression">The TIFF Compression field.</param>
    /// <param name="width">The stored width of each independently encoded segment.</param>
    /// <param name="fillOrder">The TIFF FillOrder field.</param>
    /// <param name="t4Options">The Group 3 option bits.</param>
    /// <param name="t6Options">The Group 4 option bits.</param>
    /// <returns>The validated coding with the row count left for each segment.</returns>
    /// <exception cref="NotSupportedException">The compression is not supported.</exception>
    /// <exception cref="InvalidDataException">The fill order is invalid or the active fax option field has reserved bits set.</exception>
    internal static TiffSegmentFormat CreateFormat(uint compression, int width, uint fillOrder, uint t4Options, uint t6Options)
    {
        const uint LsbFirst = 2;
        if (compression != Jpeg && !IsPackedSampleCompression(compression) && !IsFax(compression))
        {
            throw new NotSupportedException($"TIFF compression {compression} is not supported.");
        }

        if (fillOrder is not (1 or LsbFirst))
        {
            throw new InvalidDataException("Invalid TIFF fill order.");
        }

        if ((compression == Group3 && (t4Options & ~T4Mask) != 0) || (compression == Group4 && (t6Options & ~FaxUncompressed) != 0))
        {
            throw new InvalidDataException("The TIFF fax options contain reserved bits.");
        }

        return new(compression, width, 0, fillOrder == LsbFirst, t4Options, t6Options);
    }

    /// <summary>Expands a strip or tile to the exact length declared by its layout.</summary>
    /// <param name="source">The encoded segment.</param>
    /// <param name="destination">The unpacked segment's packed sample bytes.</param>
    /// <param name="format">The compression settings for the segment.</param>
    /// <param name="zlib">The image operation's optional inflater.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, TiffSegmentFormat format, BoundedZlibSession zlib, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsFax(format.Compression))
        {
            DecodeFax(source, destination, format, cancellationToken);
            return;
        }

        if (!format.LeastSignificantBitFirst)
        {
            DecodeMsb(source, destination, format, zlib, cancellationToken);
            return;
        }

        var reversed = ArrayPool<byte>.Shared.Rent(source.Length);
        try
        {
            var data = reversed.AsSpan(0, source.Length);
            ReverseBytes(source, data, 0, cancellationToken);
            DecodeMsb(data, destination, format, zlib, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(reversed);
        }
    }

    /// <summary>Reverses the bit order of an uncompressed segment in place.</summary>
    /// <param name="samples">The stored samples.</param>
    /// <param name="cancellationToken">Cancels bit reversal.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ReverseByteBits(Span<byte> samples, CancellationToken cancellationToken) => ReverseBytes(samples, samples, 0, cancellationToken);

    /// <summary>Reverses the bits of each input byte, leaving byte order unchanged.</summary>
    /// <param name="source">The LSB-first input.</param>
    /// <param name="output">The equally sized MSB-first output.</param>
    /// <param name="polarity">XOR mask applied after reversing the bits.</param>
    /// <param name="cancellationToken">Cancels bit reversal.</param>
    internal static void ReverseBytes(ReadOnlySpan<byte> source, Span<byte> output, byte polarity, CancellationToken cancellationToken)
    {
        const int BlockLength = 4_096;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, BlockLength);
            FaxByteOrder.Reverse(source[..length], output[..length], polarity);
            source = source[length..];
            output = output[length..];
        }
    }

    /// <summary>Routes non-fax segments with normalized bit order to their decoder.</summary>
    /// <param name="source">The encoded segment.</param>
    /// <param name="destination">The exact segment length.</param>
    /// <param name="format">The segment coding settings.</param>
    /// <param name="zlib">The image operation's optional inflater.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <exception cref="InvalidDataException">An uncompressed segment is truncated.</exception>
    /// <exception cref="NotSupportedException">The compression identifier is not supported.</exception>
    private static void DecodeMsb(ReadOnlySpan<byte> source, Span<byte> destination, TiffSegmentFormat format, BoundedZlibSession zlib, CancellationToken cancellationToken)
    {
        switch (format.Compression)
        {
            case Uncompressed:
            {
                if (source.Length < destination.Length)
                {
                    throw new InvalidDataException("Truncated uncompressed TIFF segment.");
                }

                source[..destination.Length].CopyTo(destination);
                break;
            }

            case Lzw:
            {
                var written = LzwReader.Decode(source, destination, LzwCode.EarlyChange, checkPadding: false, cancellationToken);
                if (written != destination.Length)
                {
                    throw new InvalidDataException("TIFF LZW data ended before filling the segment.");
                }

                break;
            }

            case PackBits:
            {
                TiffPackBits.Decode(source, destination, format.Rows, cancellationToken);
                break;
            }

            case Deflate or AdobeDeflate:
            {
                BoundedZlibSession.Decode(zlib, source, destination, cancellationToken);
                break;
            }

            case Zstandard:
            {
                ZstandardFrames.Decode(source, destination, cancellationToken);
                break;
            }

            default:
            {
                throw new NotSupportedException($"TIFF compression {format.Compression} is not supported.");
            }
        }
    }

    /// <summary>Decodes one independently framed CCITT strip or tile.</summary>
    /// <param name="source">The encoded segment.</param>
    /// <param name="destination">The packed sample bytes.</param>
    /// <param name="format">The fax coding settings.</param>
    /// <param name="cancellationToken">Cancels fax decoding.</param>
    private static void DecodeFax(ReadOnlySpan<byte> source, Span<byte> destination, TiffSegmentFormat format, CancellationToken cancellationToken)
    {
        var compression = format.Compression switch
        {
            Huffman => CcittFaxCompression.ModifiedHuffman,
            Group3 when (format.T4Options & TwoDimensional) != 0 => CcittFaxCompression.Group3Mixed,
            Group3 => CcittFaxCompression.Group3OneDimensional,
            _ => CcittFaxCompression.Group4,
        };

        var options = new CcittFaxOptions(new(format.Width, format.Rows), compression, format.LeastSignificantBitFirst);

        // TIFF 6.0 §11 allows readers that understand T.6 uncompressed data to decode it even when the flag is clear.
        var literal = format.Compression == Group4 || (format.T4Options & FaxUncompressed) != 0;
        var align = format.Compression == Group3 && (format.T4Options & AlignedEndOfLine) != 0;
        CcittFax.DecodeTiff(source, destination, options, literal, align, cancellationToken);
    }
}
