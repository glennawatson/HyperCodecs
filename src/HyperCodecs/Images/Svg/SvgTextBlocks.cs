// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>
/// Copies SVG attribute and text values out of System.Xml into pooled blocks, so no value becomes a string. Blocks never move: a value
/// handed out stays valid until <see cref="Reset"/> or <see cref="ReturnBlocks"/>.
/// </summary>
[DebuggerDisplay("SvgTextBlocks {_used} characters in the current block")]
internal sealed class SvgTextBlocks
{
    /// <summary>The length of a first block, enough for the attributes of a typical element.</summary>
    private const int BlockLength = 1024;

    /// <summary>The block receiving new text.</summary>
    private char[]? _block;

    /// <summary>The characters used in the current block.</summary>
    private int _used;

    /// <summary>Full blocks still referenced by values handed out earlier.</summary>
    private List<char[]>? _full;

    /// <summary>Gets or sets the store closed before this one, while both wait idle in <see cref="SvgRenderReads"/>.</summary>
    internal SvgTextBlocks? NextIdle { get; set; }

    /// <summary>Returns every block to the pool. <see cref="SvgRenderReads"/> owns every store and calls this when the render ends.</summary>
    internal void ReturnBlocks()
    {
        Reset();
        if (_block is not { } current)
        {
            return;
        }

        _block = null;
        ArrayPool<char>.Shared.Return(current);
    }

    /// <summary>Invalidates every value handed out, keeping the current block for the next values.</summary>
    internal void Reset()
    {
        _used = 0;
        if (_full is not { Count: > 0 } full)
        {
            return;
        }

        foreach (var block in full)
        {
            ArrayPool<char>.Shared.Return(block);
        }

        full.Clear();
    }

    /// <summary>Returns text held here, copying it only when it lies elsewhere.</summary>
    /// <param name="text">The text to hold.</param>
    /// <returns>Text valid until the next reset.</returns>
    internal ReadOnlyMemory<char> Keep(ReadOnlyMemory<char> text)
    {
        if (text.IsEmpty || Holds(text))
        {
            return text;
        }

        var destination = Reserve(text.Length);
        text.Span.CopyTo(destination.Span);
        return destination;
    }

    /// <summary>Copies the value of the reader's current attribute, text or CDATA node, decoding entities.</summary>
    /// <param name="reader">The reader on the node.</param>
    /// <returns>The value, valid until the next reset.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlyMemory<char> Append(XmlReader reader) => AppendFrom(_used, reader);

    /// <summary>Copies the value of the reader's current node directly after text that ends these blocks, keeping the two contiguous.</summary>
    /// <param name="text">Text most recently added here, or empty text.</param>
    /// <param name="reader">The reader on the next node.</param>
    /// <returns>The joined text, valid until the next reset.</returns>
    /// <exception cref="InvalidOperationException">The text is not the most recent text added here.</exception>
    internal ReadOnlyMemory<char> Extend(ReadOnlyMemory<char> text, XmlReader reader)
    {
        if (text.IsEmpty)
        {
            return Append(reader);
        }

        if (!MemoryMarshal.TryGetArray(text, out var segment) || !ReferenceEquals(segment.Array, _block) || segment.Offset + segment.Count != _used)
        {
            throw new InvalidOperationException("Only the text most recently added can be extended.");
        }

        return AppendFrom(segment.Offset, reader);
    }

    /// <summary>Copies a node's value after a run that began at <paramref name="start"/> in the current block.</summary>
    /// <param name="start">The first character of the run.</param>
    /// <param name="reader">The reader on the node.</param>
    /// <returns>The run including the value.</returns>
    private ReadOnlyMemory<char> AppendFrom(int start, XmlReader reader)
    {
        _block ??= ArrayPool<char>.Shared.Rent(BlockLength);
        while (true)
        {
            var read = reader.ReadValueChunk(_block, _used, _block.Length - _used);
            if (read == 0)
            {
                return _block.AsMemory(start, _used - start);
            }

            _used += read;
            if (_used == _block.Length)
            {
                // Carry only this value's partial text; earlier values keep their block.
                start = MoveToLargerBlock(start, _block.Length << 1);
            }
        }
    }

    /// <summary>Checks whether text already lies in one of these blocks.</summary>
    /// <param name="text">The text to test.</param>
    /// <returns>True when the text needs no copy.</returns>
    private bool Holds(ReadOnlyMemory<char> text)
    {
        if (!MemoryMarshal.TryGetArray(text, out var segment) || segment.Array is not { } array)
        {
            return false;
        }

        return ReferenceEquals(array, _block) || (_full?.Contains(array) ?? false);
    }

    /// <summary>Reserves space for text of a known length.</summary>
    /// <param name="length">The characters needed.</param>
    /// <returns>The reserved space.</returns>
    private Memory<char> Reserve(int length)
    {
        if (_block is null || _block.Length - _used < length)
        {
            _ = MoveToLargerBlock(_used, Math.Max(BlockLength, length));
        }

        var start = _used;
        _used += length;
        return _block.AsMemory(start, length);
    }

    /// <summary>Starts a new block, carrying the partial value that began at <paramref name="start"/>.</summary>
    /// <param name="start">The first character of the value being copied.</param>
    /// <param name="length">The smallest length of the new block.</param>
    /// <returns>The value's start in the new block, which is zero.</returns>
    private int MoveToLargerBlock(int start, int length)
    {
        var carried = _used - start;
        var next = ArrayPool<char>.Shared.Rent(Math.Max(length, carried << 1));
        if (_block is { } previous)
        {
            previous.AsSpan(start, carried).CopyTo(next);
            (_full ??= []).Add(previous);
        }

        _used = carried;
        _block = next;
        return 0;
    }
}
