// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Writes little-endian bit fields as specified by ISO/IEC 18181-1:2024 clause B.2.1.</summary>
internal ref struct JpegXlBitWriter
{
    /// <summary>The bit width of one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bounded byte storage for this codestream section.</summary>
    private readonly Span<byte> _destination;

    /// <summary>The pending bits below the current byte boundary.</summary>
    private ulong _pending;

    /// <summary>The number of pending bits.</summary>
    private int _pendingCount;

    /// <summary>The number of complete bytes written.</summary>
    private int _written;

    /// <summary>Initializes a new instance of the <see cref="JpegXlBitWriter"/> struct.</summary>
    /// <param name="destination">Space for the complete encoded section.</param>
    internal JpegXlBitWriter(Span<byte> destination) => _destination = destination;

    /// <summary>Gets the number of complete bytes written.</summary>
    internal readonly int Written => _written;

    /// <summary>Writes the specified number of low-order value bits.</summary>
    /// <param name="value">The value, with higher bits already clear.</param>
    /// <param name="count">The bit width of the value.</param>
    internal void Write(uint value, int count)
    {
        _pending |= (ulong)value << _pendingCount;
        _pendingCount += count;
        while (_pendingCount >= ByteBits)
        {
            _destination[_written] = (byte)_pending;
            _written++;
            _pending >>= ByteBits;
            _pendingCount -= ByteBits;
        }
    }

    /// <summary>Finishes a section with the zero padding in clause B.2.7.</summary>
    internal void Align()
    {
        if (_pendingCount == 0)
        {
            return;
        }

        Write(0, ByteBits - _pendingCount);
    }
}
