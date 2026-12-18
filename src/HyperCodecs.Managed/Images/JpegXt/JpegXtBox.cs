// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXt;

/// <summary>Collects marker fragments of one JPEG XT box.</summary>
internal sealed class JpegXtBox
{
    /// <summary>The packet first encountered in the file.</summary>
    private readonly JpegXtPacket _first;

    /// <summary>The packets of a fragmented box, including the first packet.</summary>
    private List<JpegXtPacket>? _packets;

    /// <summary>The total number of payload bytes supplied by the markers.</summary>
    private int _length;

    /// <summary>Initializes a new instance of the <see cref="JpegXtBox"/> class.</summary>
    /// <param name="packet">The first packet encountered.</param>
    internal JpegXtBox(in JpegXtPacket packet)
    {
        _first = packet;
        _length = packet.Payload.Length;
    }

    /// <summary>Adds a packet to this box.</summary>
    /// <param name="packet">The packet from the next marker.</param>
    /// <exception cref="InvalidDataException">The packet size or length does not match the box.</exception>
    internal void Append(in JpegXtPacket packet)
    {
        if (packet.PayloadLength != _first.PayloadLength || packet.UsesExtendedLength != _first.UsesExtendedLength
            || packet.Payload.Length > _first.PayloadLength - _length)
        {
            throw new InvalidDataException("Inconsistent JPEG XT box length.");
        }

        _packets ??= [_first];
        _packets.Add(packet);
        _length += packet.Payload.Length;
    }

    /// <summary>Validates the complete box and orders its fragments.</summary>
    /// <exception cref="InvalidDataException">The box is incomplete or contains duplicate fragments.</exception>
    internal void Complete()
    {
        if (_length != _first.PayloadLength)
        {
            throw new InvalidDataException("Incomplete JPEG XT box.");
        }

        if (_packets is null)
        {
            return;
        }

        _packets.Sort(static (left, right) => left.Sequence.CompareTo(right.Sequence));
        for (var index = 1; index < _packets.Count; index++)
        {
            if (_packets[index - 1].Sequence == _packets[index].Sequence)
            {
                throw new InvalidDataException("Repeated JPEG XT box fragment.");
            }
        }
    }

    /// <summary>Gets the complete payload, reusing the input memory for a single packet.</summary>
    /// <param name="cancellationToken">Cancels the copy between packets.</param>
    /// <returns>The bytes of the box in sequence order.</returns>
    internal ReadOnlyMemory<byte> GetPayload(CancellationToken cancellationToken)
    {
        if (_packets is null)
        {
            return _first.Payload;
        }

        var result = GC.AllocateUninitializedArray<byte>(_length);
        var offset = 0;
        foreach (var packet in _packets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            packet.Payload.Span.CopyTo(result.AsSpan(offset));
            offset += packet.Payload.Length;
        }

        return result;
    }
}
