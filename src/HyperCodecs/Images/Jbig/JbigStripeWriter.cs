// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jbig;

/// <summary>Writes a protected stripe payload, dropping the dummy first byte and optional trailing zeros.</summary>
/// <param name="destination">The output positioned at the start of the payload.</param>
/// <param name="scratch">The nonempty scratch buffer that batches output.</param>
/// <param name="cancellationToken">Cancels writing, including long runs released by a carry.</param>
internal ref struct JbigStripeWriter(IBufferWriter<byte> destination, Span<byte> scratch, CancellationToken cancellationToken)
{
    /// <summary>The bounded scratch span for pending output.</summary>
    private readonly Span<byte> _scratch = scratch;

    /// <summary>The number of bytes buffered for the destination.</summary>
    private int _length;

    /// <summary>The zero bytes to emit only if a later nonzero arithmetic byte arrives.</summary>
    private int _pendingZeros;

    /// <summary>Whether the dummy byte still precedes the payload.</summary>
    private bool _skipFirst = true;

    /// <summary>Stages an arithmetic byte, escaping FF and keeping final zeros pending.</summary>
    /// <param name="value">The unescaped arithmetic byte.</param>
    internal void Write(byte value)
    {
        if (_skipFirst)
        {
            _skipFirst = false;
            return;
        }

        if (value == 0)
        {
            _pendingZeros++;
            return;
        }

        DrainZeros();
        Append(value);
        if (value != JbigMarkers.Escape)
        {
            return;
        }

        // The protection byte belongs to FF and is not arithmetic zero padding.
        Append(0);
    }

    /// <summary>Stages zeros from a carry into a stack of tentative FF bytes.</summary>
    /// <param name="count">The number of zeros after the carry-adjusted byte.</param>
    internal void StageZeros(int count) => _pendingZeros += count;

    /// <summary>Writes buffered bytes without writing pending final zero padding.</summary>
    internal void Finish()
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_length == 0)
        {
            return;
        }

        Flush();
    }

    /// <summary>Writes the pending arithmetic zeros before a nonzero byte.</summary>
    private void DrainZeros()
    {
        while (_pendingZeros > 0)
        {
            if (_length == _scratch.Length)
            {
                Flush();
            }

            var count = Math.Min(_pendingZeros, _scratch.Length - _length);
            _scratch.Slice(_length, count).Clear();
            _pendingZeros -= count;
            _length += count;
        }
    }

    /// <summary>Appends a protected byte to the outgoing buffer.</summary>
    /// <param name="value">The byte to buffer.</param>
    private void Append(byte value)
    {
        if (_length == _scratch.Length)
        {
            Flush();
        }

        _scratch[_length] = value;
        _length++;
    }

    /// <summary>Appends the buffered payload to the caller's writer.</summary>
    private void Flush()
    {
        cancellationToken.ThrowIfCancellationRequested();
        destination.Write(_scratch[.._length]);
        _length = 0;
    }
}
