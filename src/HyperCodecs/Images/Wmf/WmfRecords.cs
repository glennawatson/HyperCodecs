// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Wmf;

/// <summary>Walks the word-framed WMF record stream without copying it.</summary>
internal ref struct WmfRecords
{
    /// <summary>The minimum record size in words.</summary>
    internal const int RecordHeaderWords = 3;

    /// <summary>The minimum record size in bytes.</summary>
    internal const int RecordHeaderBytes = RecordHeaderWords * sizeof(ushort);

    /// <summary>The exclusive end of the record stream.</summary>
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>The offset of the next record.</summary>
    private int _position;

    /// <summary>Initializes a new instance of the <see cref="WmfRecords"/> struct.</summary>
    /// <param name="data">The complete input.</param>
    /// <param name="header">The validated WMF header.</param>
    internal WmfRecords(ReadOnlySpan<byte> data, scoped in WmfHeader header)
    {
        _data = data[..header.End];
        _position = header.RecordOffset;
    }

    /// <summary>Writes the leading length and function of a WMF record.</summary>
    /// <param name="destination">The prefix storage.</param>
    /// <param name="words">The whole record length in words, including the prefix.</param>
    /// <param name="function">The complete WMF function code.</param>
    internal static void WritePrefix(Span<byte> destination, uint words, ushort function)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, words);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[sizeof(uint)..], function);
    }

    /// <summary>Reads a complete record and verifies that the last record is EOF.</summary>
    /// <param name="type">The record function.</param>
    /// <param name="parameters">The bounded payload, without the record prefix.</param>
    /// <param name="cancellationToken">Cancels record parsing.</param>
    /// <returns>Whether the record precedes EOF.</returns>
    /// <exception cref="InvalidDataException">A record or the stream terminator is malformed.</exception>
    internal bool Read(out WmfRecordType type, out ReadOnlySpan<byte> parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = _data[_position..];
        if (remaining.Length < RecordHeaderBytes)
        {
            throw new InvalidDataException("The WMF record stream is missing a complete end record.");
        }

        var words = BinaryPrimitives.ReadUInt32LittleEndian(remaining);
        if (words < RecordHeaderWords || words > remaining.Length / sizeof(ushort))
        {
            throw new InvalidDataException("A WMF record exceeds the declared record stream or is too short.");
        }

        var length = (int)words * sizeof(ushort);
        type = (WmfRecordType)remaining[sizeof(uint)];
        parameters = remaining[RecordHeaderBytes..length];
        _position += length;
        if (type != WmfRecordType.End)
        {
            return true;
        }

        if (!parameters.IsEmpty || _position != _data.Length || BinaryPrimitives.ReadUInt16LittleEndian(remaining[sizeof(uint)..]) != 0)
        {
            throw new InvalidDataException("The WMF end record is invalid.");
        }

        return false;
    }
}
