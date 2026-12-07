// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression;

/// <summary>Tracks the longest known prefix and writes codes using the TIFF or PDF LZW width convention.</summary>
internal ref struct LzwWriteDictionary
{
    /// <summary>The dictionary capacity, with at least half the hash slots free.</summary>
    internal const int HashCapacity = 1 << HashBits;

    /// <summary>The number of high hash bits used to index a slot.</summary>
    private const int HashBits = 13;

    /// <summary>The mask for a code in the low bits of a hash slot.</summary>
    private const uint CodeMask = LzwCode.TableSize - 1;

    /// <summary>The packed prefix-and-suffix keys and code identifiers, or zero for an empty slot.</summary>
    private readonly Span<uint> _lookup;

    /// <summary>The number of entries by which to advance width growth.</summary>
    private readonly int _earlyChange;

    /// <summary>The first entry not used before clearing.</summary>
    private readonly int _clearAt;

    /// <summary>The code stream writer.</summary>
    private LzwCodeOutput _output;

    /// <summary>The current prefix, or -1 when the source is empty.</summary>
    private int _prefix;

    /// <summary>The next dictionary identifier to allocate.</summary>
    private int _next;

    /// <summary>The width of the next data code.</summary>
    private int _width;

    /// <summary>The next dictionary size that widens the code or clears the table.</summary>
    private int _transition;

    /// <summary>Initializes a new instance of the <see cref="LzwWriteDictionary"/> struct.</summary>
    /// <param name="lookup">The working dictionary.</param>
    /// <param name="destination">The output span, or an empty span for sizing only.</param>
    /// <param name="earlyChange">The number of entries by which to advance width growth.</param>
    /// <param name="clearAt">The first entry not used before clearing.</param>
    internal LzwWriteDictionary(Span<uint> lookup, Span<byte> destination, int earlyChange, int clearAt)
    {
        _lookup = lookup;
        _earlyChange = earlyChange;
        _clearAt = clearAt;
        _output = new(destination);
        _prefix = -1;
        _next = LzwCode.FirstString;
        _width = LzwCode.InitialWidth;
        _transition = (1 << LzwCode.InitialWidth) + 1 - earlyChange;
        _lookup.Clear();
        _output.Write(LzwCode.Clear, _width);
    }

    /// <summary>Gets the complete bytes written into the current output span.</summary>
    internal readonly int BytesWritten => _output.BytesWritten;

    /// <summary>Feeds a nonempty run of bytes without resetting the dictionary.</summary>
    /// <param name="source">The next bytes to compress.</param>
    internal void Append(scoped ReadOnlySpan<byte> source)
    {
        if (_prefix < 0)
        {
            _prefix = source[0];
            source = source[1..];
        }

        foreach (var sample in source)
        {
            AppendByte(sample);
        }
    }

    /// <summary>Continues encoding into a fresh span after the caller commits the previous one.</summary>
    /// <param name="destination">The next writable span.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ContinueIn(Span<byte> destination) => _output.ContinueIn(destination);

    /// <summary>Writes the pending data and end marker, then rounds up to a byte boundary.</summary>
    /// <returns>The number of encoded bytes.</returns>
    internal int Finish()
    {
        if (_prefix >= 0)
        {
            _output.Write(_prefix, _width);
        }

        // The decoder may add one entry when it consumes the final data code.
        var endWidth = _width < LzwCode.MaximumWidth && _next == (1 << _width) - _earlyChange ? _width + 1 : _width;
        _output.Write(LzwCode.End, endWidth);
        return _output.Finish();
    }

    /// <summary>Finds or creates the dictionary entry ending in the supplied byte.</summary>
    /// <param name="sample">The next source byte.</param>
    private void AppendByte(byte sample)
    {
        const uint HashMultiplier = 0x9E37_79B1;
        const int HashShift = (sizeof(uint) * LzwCode.ByteBits) - HashBits;
        var key = ((uint)_prefix << LzwCode.ByteBits) | sample;
        var slot = (int)(unchecked(key * HashMultiplier) >> HashShift);
        for (var entry = _lookup[slot]; entry != 0; entry = _lookup[slot])
        {
            if ((entry >> LzwCode.MaximumWidth) == key)
            {
                _prefix = (int)(entry & CodeMask);
                return;
            }

            slot = (slot + 1) & (HashCapacity - 1);
        }

        _output.Write(_prefix, _width);
        _lookup[slot] = (key << LzwCode.MaximumWidth) | (uint)_next;
        _next++;
        _prefix = sample;
        if (_next == _transition)
        {
            AdvanceWidth();
        }
    }

    /// <summary>Widens the next encoder code or clears a full table.</summary>
    private void AdvanceWidth()
    {
        if (_width < LzwCode.MaximumWidth)
        {
            _width++;
            _transition = _width == LzwCode.MaximumWidth ? _clearAt : (1 << _width) + 1 - _earlyChange;
            return;
        }

        _output.Write(LzwCode.Clear, _width);
        _lookup.Clear();
        _next = LzwCode.FirstString;
        _width = LzwCode.InitialWidth;
        _transition = (1 << LzwCode.InitialWidth) + 1 - _earlyChange;
    }
}
