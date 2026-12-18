// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Matroska;

/// <summary>Writes known-size EBML elements without staging or backpatching their bodies.</summary>
internal static class EbmlOutput
{
    /// <summary>The largest known Element Data Size, excluding the eight-byte unknown-size sentinel.</summary>
    internal const ulong MaximumElementSize = 0x00FF_FFFF_FFFF_FFFEUL;

    /// <summary>The number of data bits contributed by each byte of a VINT.</summary>
    private const int VintBitsPerByte = 7;

    /// <summary>The number of bits in one byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The largest span requested for a payload copy.</summary>
    private const int CopyChunkBytes = 64 * 1_024;

    /// <summary>Gets the number of bytes written for a complete element.</summary>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="size">The body length, within the known size range.</param>
    /// <returns>The total element length in bytes.</returns>
    internal static ulong ElementLength(uint identifier, ulong size) => (ulong)HeaderLength(identifier, size) + size;

    /// <summary>Gets the number of bytes occupied by an unsigned integer element.</summary>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="value">The unsigned value.</param>
    /// <returns>The total element length in bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong UnsignedLength(uint identifier, ulong value) => ElementLength(identifier, (ulong)IntegerWidth(value));

    /// <summary>Gets the number of bytes written for the identifier and size.</summary>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="size">The body length, within the known size range.</param>
    /// <returns>The header length in bytes.</returns>
    internal static int HeaderLength(uint identifier, ulong size) => IntegerWidth(identifier) + SizeWidth(size);

    /// <summary>Appends an element header without writing its body.</summary>
    /// <param name="destination">The destination for the serialized header.</param>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="size">The length of the body that follows.</param>
    internal static void WriteHeader(IBufferWriter<byte> destination, uint identifier, ulong size)
    {
        var length = HeaderLength(identifier, size);
        WriteHeader(destination.GetSpan(length), identifier, size);
        destination.Advance(length);
    }

    /// <summary>Writes an element header in caller-provided space.</summary>
    /// <param name="output">The destination with room for the header.</param>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="size">The length of the body that follows.</param>
    internal static void WriteHeader(Span<byte> output, uint identifier, ulong size)
    {
        var identifierWidth = IntegerWidth(identifier);
        var sizeWidth = SizeWidth(size);
        WriteInteger(output[..identifierWidth], identifier);
        WriteInteger(output.Slice(identifierWidth, sizeWidth), (1UL << (sizeWidth * VintBitsPerByte)) | size);
    }

    /// <summary>Appends one unsigned integer element in big-endian order.</summary>
    /// <param name="destination">The destination for the complete element.</param>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="value">The unsigned value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteUnsigned(IBufferWriter<byte> destination, uint identifier, ulong value) => WriteFixed(destination, identifier, value, IntegerWidth(value));

    /// <summary>Appends one IEEE 754 binary64 element in big-endian order.</summary>
    /// <param name="destination">The destination for the complete element.</param>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="value">The finite floating-point value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteFloat(IBufferWriter<byte> destination, uint identifier, double value) => WriteFixed(destination, identifier, BitConverter.DoubleToUInt64Bits(value), sizeof(double));

    /// <summary>Appends raw element data in bounded chunks.</summary>
    /// <param name="destination">The destination for the unmodified data.</param>
    /// <param name="bytes">The bytes to write.</param>
    /// <param name="cancellationToken">Cancels between chunks.</param>
    internal static void WritePayload(IBufferWriter<byte> destination, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        while (!bytes.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(bytes.Length, CopyChunkBytes);

            // Span.CopyTo uses the runtime's hardware-accelerated memory copy when available.
            bytes[..count].CopyTo(destination.GetSpan(count));
            destination.Advance(count);
            bytes = bytes[count..];
        }
    }

    /// <summary>Writes a numeric element whose integer bits and width are known.</summary>
    /// <param name="destination">The destination for the complete element.</param>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="bits">The payload bits.</param>
    /// <param name="width">The byte width of the payload.</param>
    private static void WriteFixed(IBufferWriter<byte> destination, uint identifier, ulong bits, int width)
    {
        var headerLength = HeaderLength(identifier, (ulong)width);
        var length = headerLength + width;
        var output = destination.GetSpan(length);
        WriteHeader(output, identifier, (ulong)width);
        WriteInteger(output.Slice(headerLength, width), bits);
        destination.Advance(length);
    }

    /// <summary>Gets the minimum byte width of an integer payload or element identifier.</summary>
    /// <param name="value">The unsigned integer.</param>
    /// <returns>The width in bytes.</returns>
    private static int IntegerWidth(ulong value) => (BitOperations.Log2(value) / BitsPerByte) + 1;

    /// <summary>Gets the minimum known size width (RFC 8794, §6).</summary>
    /// <param name="size">The element's payload length.</param>
    /// <returns>The VINT width in bytes.</returns>
    private static int SizeWidth(ulong size) => (BitOperations.Log2(size + 1) / VintBitsPerByte) + 1;

    /// <summary>Writes an unsigned value using exactly the requested number of bytes.</summary>
    /// <param name="output">The exact-width destination.</param>
    /// <param name="bits">The unsigned payload.</param>
    private static void WriteInteger(Span<byte> output, ulong bits)
    {
        Span<byte> buffer = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64BigEndian(buffer, bits);
        buffer[^output.Length..].CopyTo(output);
    }
}
