// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Keeps compressed candidates until the global dictionary cost can be decided.</summary>
internal ref struct RetainedBilevelPayloads
{
    /// <summary>The smallest rental used to pack multiple short segments together.</summary>
    private const int BlockLength = 64 * 1024;

    /// <summary>Payload blocks, so the entire batch need not fit in one array.</summary>
    private DictionaryScratch<byte[]> _blocks;

    /// <summary>The committed length of the current block.</summary>
    private int _written;

    /// <summary>Retains one payload without copying or growing earlier blocks.</summary>
    /// <param name="payload">The complete segment data.</param>
    /// <returns>The address of the saved segment.</returns>
    internal RetainedPayload Add(scoped ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty)
        {
            return default;
        }

        if (_blocks.Count == 0 || payload.Length > _blocks.Values[^1].Length - _written)
        {
            Rent(payload.Length);
        }

        var block = _blocks.Count - 1;
        payload.CopyTo(_blocks.Values[block].AsSpan(_written));
        var retained = new RetainedPayload(block, _written, payload.Length);
        _written += payload.Length;
        return retained;
    }

    /// <summary>Resolves the saved bytes of an encoded segment.</summary>
    /// <param name="payload">The saved address.</param>
    /// <returns>The segment data, or an empty span for no segment.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly ReadOnlySpan<byte> Read(in RetainedPayload payload) =>
        payload.Length == 0 ? [] : _blocks.Values[payload.Block].AsSpan(payload.Offset, payload.Length);

    /// <summary>Returns every rental after output or after a failed encode.</summary>
    internal void Release()
    {
        foreach (var block in _blocks.Values)
        {
            ArrayPool<byte>.Shared.Return(block);
        }

        _blocks.Release();
        _written = 0;
    }

    /// <summary>Starts a block large enough to hold the next segment contiguously.</summary>
    /// <param name="minimum">The required segment length in bytes.</param>
    private void Rent(int minimum)
    {
        var block = ArrayPool<byte>.Shared.Rent(Math.Max(BlockLength, minimum));
        try
        {
            _blocks.Add(block);
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(block);
            throw;
        }

        _written = 0;
    }
}
