// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>Encodes the PNG bytes directly in the SVG writer's space, carrying at most two bytes between writes.</summary>
internal record struct SvgBase64Writer : IBufferWriter<byte>
{
    /// <summary>The number of input bytes in one full base64 group.</summary>
    private const int GroupLength = 3;

    /// <summary>The SVG writer, with the data URL prefix committed.</summary>
    private readonly IBufferWriter<byte> _destination;

    /// <summary>Cancels reserving or committing output.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The SVG writer's uncommitted raw and encoded space.</summary>
    private Memory<byte> _reservation;

    /// <summary>The raw capacity offered to the upstream writer.</summary>
    private int _available;

    /// <summary>The little-endian bytes that have not yet completed a group.</summary>
    private ushort _tail;

    /// <summary>The number of bytes currently stored in the tail.</summary>
    private int _tailLength;

    /// <summary>Initializes a new instance of the <see cref="SvgBase64Writer"/> struct.</summary>
    /// <param name="destination">The SVG writer, with the data URL prefix committed.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal SvgBase64Writer(IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        _destination = destination;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Appends padding for the final incomplete group, if any.</summary>
    internal void Finish()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_tailLength == 0)
        {
            return;
        }

        var output = _destination.GetSpan(Base64.GetMaxEncodedToUtf8Length(_tailLength));
        BinaryPrimitives.WriteUInt16LittleEndian(output, _tail);
        Encode(output, _tailLength);
        _tailLength = 0;
        _tail = 0;
    }

    /// <inheritdoc />
    void IBufferWriter<byte>.Advance(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _available);
        _cancellationToken.ThrowIfCancellationRequested();
        if (count == 0)
        {
            return;
        }

        var raw = _reservation.Span;
        var total = _tailLength + count;
        var complete = total - (total % GroupLength);
        SaveTail(raw[complete..total]);
        if (complete != 0)
        {
            Encode(raw, complete);
        }

        _reservation = default;
        _available = 0;
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => Reserve(sizeHint);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => Reserve(sizeHint).Span;

    /// <summary>Reserves space for the upstream bytes and their base64 expansion.</summary>
    /// <param name="sizeHint">The minimum raw capacity needed by the PNG writer.</param>
    /// <returns>The caller's raw write region, after any saved bytes.</returns>
    private Memory<byte> Reserve(int sizeHint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        _cancellationToken.ThrowIfCancellationRequested();
        _available = Math.Max(1, sizeHint);
        var rawLength = checked(_tailLength + _available);
        _reservation = _destination.GetMemory(Base64.GetMaxEncodedToUtf8Length(rawLength));
        BinaryPrimitives.WriteUInt16LittleEndian(_reservation.Span, _tail);
        return _reservation.Slice(_tailLength, _available);
    }

    /// <summary>Commits a base64 block after transforming the raw bytes in place.</summary>
    /// <param name="buffer">The final output writer's uncommitted space.</param>
    /// <param name="length">The number of raw bytes starting at the beginning of the buffer.</param>
    /// <exception cref="InvalidOperationException">The output writer did not provide the requested capacity.</exception>
    private void Encode(Span<byte> buffer, int length)
    {
        if (Base64.EncodeToUtf8InPlace(buffer, length, out var written) != OperationStatus.Done)
        {
            throw new InvalidOperationException("The SVG base64 output reservation is too small.");
        }

        _destination.Advance(written);
    }

    /// <summary>Saves an incomplete group before overwriting the PNG bytes with base64.</summary>
    /// <param name="tail">The remaining zero, one or two bytes.</param>
    private void SaveTail(ReadOnlySpan<byte> tail)
    {
        _tailLength = tail.Length;
        _tail = _tailLength switch
        {
            0 => 0,
            1 => tail[0],
            _ => BinaryPrimitives.ReadUInt16LittleEndian(tail),
        };
    }
}
