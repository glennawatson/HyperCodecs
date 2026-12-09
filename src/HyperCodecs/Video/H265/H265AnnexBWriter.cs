// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.H265;

/// <summary>Writes HEVC Annex B start codes and clause 7.3.1.1 emulation prevention.</summary>
internal ref struct H265AnnexBWriter
{
    /// <summary>The number of zeros before an emulation prevention byte.</summary>
    private const int EscapeZeros = 2;

    /// <summary>The emulation prevention byte and largest byte that must be escaped.</summary>
    private const byte EscapeByte = 3;

    /// <summary>The writer for the encapsulated byte stream.</summary>
    private readonly IBufferWriter<byte> _destination;

    /// <summary>The trailing zeros of the encapsulated payload; escapes break the run.</summary>
    private int _zeros;

    /// <summary>Initializes a new instance of the <see cref="H265AnnexBWriter"/> struct.</summary>
    /// <param name="destination">The forward-only byte stream.</param>
    internal H265AnnexBWriter(IBufferWriter<byte> destination) => _destination = destination;

    /// <summary>Starts a layer-zero, temporal-layer-zero NAL unit.</summary>
    /// <param name="type">The HEVC NAL unit type.</param>
    internal void Start(int type)
    {
        const int HeaderBytes = sizeof(uint) + H265NetworkAbstractionLayer.HeaderBytes;
        var header = _destination.GetSpan(HeaderBytes);
        BinaryPrimitives.WriteUInt32BigEndian(header, 1);
        header[sizeof(uint)] = (byte)(type << 1);
        header[HeaderBytes - 1] = 1;
        _destination.Advance(HeaderBytes);
        _zeros = 0;
    }

    /// <summary>Appends raw payload bytes, escaping across calls within the NAL unit.</summary>
    /// <param name="rawByteSequencePayload">A byte-aligned segment of the raw payload.</param>
    internal void Write(scoped ReadOnlySpan<byte> rawByteSequencePayload)
    {
        if (_zeros != EscapeZeros && !rawByteSequencePayload.Contains((byte)0))
        {
            rawByteSequencePayload.CopyTo(_destination.GetSpan(rawByteSequencePayload.Length));
            _destination.Advance(rawByteSequencePayload.Length);
            _zeros = 0;
            return;
        }

        WriteEscaped(rawByteSequencePayload);
    }

    /// <summary>Escapes payloads that contain zeros or follow two trailing zeros.</summary>
    /// <param name="rawByteSequencePayload">A nonempty raw payload segment.</param>
    private void WriteEscaped(scoped ReadOnlySpan<byte> rawByteSequencePayload)
    {
        var length = 0;
        var zeros = _zeros;
        var output = _destination.GetSpan(rawByteSequencePayload.Length + ((rawByteSequencePayload.Length + 1) / EscapeZeros));
        foreach (var value in rawByteSequencePayload)
        {
            if (zeros == EscapeZeros && value <= EscapeByte)
            {
                output[length] = EscapeByte;
                length++;
                zeros = 0;
            }

            output[length] = value;
            length++;
            zeros = value == 0 ? zeros + 1 : 0;
        }

        _destination.Advance(length);
        _zeros = zeros;
    }
}
