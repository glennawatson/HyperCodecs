// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression;

/// <summary>Encodes and decodes the PDF LZW filter (ISO 32000-2, 7.4.4.2 and 7.4.4.3).</summary>
public static class PdfLzw
{
    /// <summary>Gets an output capacity for encoding in one pass.</summary>
    /// <param name="sourceLength">The uncompressed byte count.</param>
    /// <returns>A capacity that fits any encoded stream of the given input length.</returns>
    public static int GetMaximumEncodedLength(int sourceLength)
    {
        const int FixedMarkers = 2;
        const int NewStrings = LzwCode.TableSize - LzwCode.FirstString;
        ArgumentOutOfRangeException.ThrowIfNegative(sourceLength);
        var codes = (long)sourceLength + (sourceLength / NewStrings) + FixedMarkers;
        var bytes = ((codes * LzwCode.MaximumWidth) + LzwCode.ByteBits - 1) / LzwCode.ByteBits;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bytes, (long)Array.MaxLength, nameof(sourceLength));
        return (int)bytes;
    }

    /// <summary>Counts the exact number of encoded bytes, including end padding.</summary>
    /// <param name="source">The bytes to compress, after any sample prediction.</param>
    /// <param name="earlyChange">The PDF EarlyChange value: zero or one, with one used by default in PDF.</param>
    /// <param name="cancellationToken">Cancels between input batches.</param>
    /// <returns>The exact output capacity required by <see cref="Encode"/>.</returns>
    public static int GetEncodedLength(ReadOnlySpan<byte> source, int earlyChange, CancellationToken cancellationToken)
    {
        ValidateEarlyChange(earlyChange);
        return LzwWriter.Encode(source, [], earlyChange, LzwCode.TableSize, cancellationToken);
    }

    /// <summary>Writes a byte-aligned LZW stream suitable for PDF's LZWDecode filter.</summary>
    /// <param name="source">The bytes to compress, after any sample prediction.</param>
    /// <param name="destination">The output buffer. It must not overlap the input.</param>
    /// <param name="earlyChange">The PDF EarlyChange value: zero or one, with one used by default in PDF.</param>
    /// <param name="cancellationToken">Cancels between input batches.</param>
    /// <returns>The number of bytes written.</returns>
    public static int Encode(ReadOnlySpan<byte> source, Span<byte> destination, int earlyChange, CancellationToken cancellationToken)
    {
        ValidateEarlyChange(earlyChange);
        ArgumentOutOfRangeException.ThrowIfEqual(destination.IsEmpty, true, nameof(destination));
        ArgumentOutOfRangeException.ThrowIfEqual(source.Overlaps(destination), true, nameof(destination));
        return LzwWriter.Encode(source, destination, earlyChange, LzwCode.TableSize, cancellationToken);
    }

    /// <summary>Appends a complete LZW stream without reserving space for the entire output at once.</summary>
    /// <typeparam name="TWriter">The encoded payload writer.</typeparam>
    /// <param name="source">The bytes to compress, after any sample prediction.</param>
    /// <param name="destination">The output writer. It must not borrow the input storage.</param>
    /// <param name="earlyChange">The PDF EarlyChange value: zero or one, with one used by default in PDF.</param>
    /// <param name="cancellationToken">Cancels between input batches. The destination may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    public static void EncodeTo<TWriter>(scoped ReadOnlySpan<byte> source, scoped ref TWriter destination, int earlyChange, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        _ = destination ?? throw new ArgumentNullException(nameof(destination));
        ValidateEarlyChange(earlyChange);
        LzwWriter.EncodeTo(source, ref destination, earlyChange, cancellationToken);
    }

    /// <summary>Expands one complete LZW stream into a caller-owned buffer.</summary>
    /// <param name="source">The encoded stream, ending with an end code and zero padding to the next byte.</param>
    /// <param name="destination">The maximum allowed output. It must not overlap the input.</param>
    /// <param name="earlyChange">The PDF EarlyChange value: zero or one, with one used by default in PDF.</param>
    /// <param name="cancellationToken">Cancels between codes.</param>
    /// <returns>The actual decompressed length. Any sample prediction remains applied.</returns>
    /// <exception cref="InvalidDataException">The stream is malformed or expands past the destination.</exception>
    public static int Decode(ReadOnlySpan<byte> source, Span<byte> destination, int earlyChange, CancellationToken cancellationToken)
    {
        ValidateEarlyChange(earlyChange);
        ArgumentOutOfRangeException.ThrowIfEqual(source.Overlaps(destination), true, nameof(destination));
        return LzwReader.Decode(source, destination, earlyChange, checkPadding: true, cancellationToken);
    }

    /// <summary>Appends all readable LZW data without requiring an initial clear, an end code, or valid end padding.</summary>
    /// <typeparam name="TBuffer">The output buffer type.</typeparam>
    /// <param name="source">The encoded stream.</param>
    /// <param name="destination">The growable output. It controls the output limit and must not borrow the input storage.</param>
    /// <param name="earlyChange">The PDF EarlyChange value: zero or one, with one used by default in PDF.</param>
    /// <param name="cancellationToken">Cancels between codes. The buffer keeps any bytes already written.</param>
    /// <returns>False when an undefined code cut the output short; any readable prefix remains in the buffer.</returns>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    public static bool DecodeAvailable<TBuffer>(scoped ReadOnlySpan<byte> source, scoped ref TBuffer destination, int earlyChange, CancellationToken cancellationToken)
        where TBuffer : ILzwDecodeBuffer, allows ref struct
    {
        _ = destination ?? throw new ArgumentNullException(nameof(destination));
        ValidateEarlyChange(earlyChange);
        return LzwRecoveryReader.Decode(source, ref destination, earlyChange, cancellationToken);
    }

    /// <summary>Rejects a width change other than one of the two PDF conventions.</summary>
    /// <param name="earlyChange">The EarlyChange value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ValidateEarlyChange(int earlyChange) => ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)earlyChange, 1U, nameof(earlyChange));
}
