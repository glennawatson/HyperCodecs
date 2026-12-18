// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Batches complete coded bytes in scratch storage owned by the caller.</summary>
internal static class EntropyByteBuffer
{
    /// <summary>Stages a byte, writing out a full batch before appending it.</summary>
    /// <typeparam name="TWriter">The caller's buffer writer or its stack-only view.</typeparam>
    /// <param name="scratch">The nonempty buffer for pending bytes.</param>
    /// <param name="length">The number of pending bytes.</param>
    /// <param name="destination">The output at the current write position.</param>
    /// <param name="value">The complete coded byte.</param>
    /// <param name="cancellationToken">Cancels when a batch is written.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Append<TWriter>(scoped Span<byte> scratch, scoped ref int length, TWriter destination, byte value, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        if (length == scratch.Length)
        {
            Flush(scratch, ref length, destination, cancellationToken);
        }

        scratch[length] = value;
        length++;
    }

    /// <summary>Commits the pending batch and resets its length.</summary>
    /// <typeparam name="TWriter">The caller's buffer writer or its stack-only view.</typeparam>
    /// <param name="scratch">The buffer holding the pending bytes.</param>
    /// <param name="length">The number of pending bytes.</param>
    /// <param name="destination">The output at the current write position.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    internal static void Flush<TWriter>(scoped ReadOnlySpan<byte> scratch, scoped ref int length, TWriter destination, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        cancellationToken.ThrowIfCancellationRequested();
        scratch[..length].CopyTo(destination.GetSpan(length));
        destination.Advance(length);
        length = 0;
    }
}
