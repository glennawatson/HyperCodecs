// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression;

/// <summary>Tracks the dictionary and previous string of one TIFF or PDF LZW stream.</summary>
/// <param name="entries">The fixed-capacity working table.</param>
/// <param name="earlyChange">The number of entries by which to advance a width increase.</param>
internal ref struct LzwReadDictionary(Span<LzwDecodedString> entries, int earlyChange)
{
    /// <summary>Entries point back into bytes that have already been written.</summary>
    private readonly Span<LzwDecodedString> _entries = entries;

    /// <summary>The first unassigned dictionary code.</summary>
    private int _next = LzwCode.FirstString;

    /// <summary>The most recently decoded string, or an empty value after a clear code.</summary>
    private LzwDecodedString _previous;

    /// <summary>Gets the number of bits in the next code.</summary>
    internal int Width { get; private set; } = LzwCode.InitialWidth;

    /// <summary>Copies an earlier string and optionally appends its first byte.</summary>
    /// <param name="earlier">The earlier output range.</param>
    /// <param name="target">The space reserved for the new string.</param>
    /// <param name="repeatsFirstByte">Whether the first byte follows the copied range.</param>
    internal static void CopyString(ReadOnlySpan<byte> earlier, Span<byte> target, bool repeatsFirstByte)
    {
        earlier.CopyTo(target);
        if (repeatsFirstByte)
        {
            target[earlier.Length] = earlier[0];
        }
    }

    /// <summary>Resets the dictionary without clearing entries that cannot be referenced.</summary>
    internal void Clear()
    {
        _next = LzwCode.FirstString;
        _previous = default;
        Width = LzwCode.InitialWidth;
    }

    /// <summary>Expands one data code and records the transition from the preceding string.</summary>
    /// <param name="code">The next literal or dictionary code.</param>
    /// <param name="destination">The complete output buffer, including previously decoded bytes.</param>
    /// <param name="offset">The next byte to write.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="InvalidDataException">The code is undefined or its expansion does not fit.</exception>
    internal int Expand(int code, Span<byte> destination, int offset)
    {
        if (code < LzwCode.Clear)
        {
            if (offset == destination.Length)
            {
                throw OutputTooShort();
            }

            destination[offset] = (byte)code;
            Insert(offset, 1);
            return 1;
        }

        if (!TryResolve(code, out var entry, out var repeatsFirstByte))
        {
            throw new InvalidDataException("LZW references an undefined dictionary string.");
        }

        var (start, length) = entry;
        var count = repeatsFirstByte ? length + 1 : length;
        var target = destination[offset..];
        if (count > target.Length)
        {
            throw OutputTooShort();
        }

        CopyString(destination.Slice(start, length), target, repeatsFirstByte);
        Insert(offset, count);
        return count;
    }

    /// <summary>Finds where a dictionary string was first written.</summary>
    /// <param name="code">A non-literal dictionary code.</param>
    /// <param name="entry">The earlier output range.</param>
    /// <param name="repeatsFirstByte">Whether the first byte follows the copied range.</param>
    /// <returns>Whether the code can be expanded.</returns>
    internal readonly bool TryResolve(int code, out LzwDecodedString entry, out bool repeatsFirstByte)
    {
        repeatsFirstByte = code == _next;
        entry = code < _next ? _entries[code] : _previous;
        return code < _next || (repeatsFirstByte && entry.Length != 0);
    }

    /// <summary>Appends a string and widens the next code at the stream's transition point.</summary>
    /// <param name="offset">The start of the newly decoded string.</param>
    /// <param name="length">The length of the newly decoded string.</param>
    internal void Insert(int offset, int length)
    {
        var previous = _previous;
        _previous = new(offset, length);
        if (previous.Length == 0 || _next == LzwCode.TableSize)
        {
            return;
        }

        // The previous string and the next byte are contiguous in the output.
        _entries[_next] = new(previous.Offset, previous.Length + 1);
        _next++;
        if (Width < LzwCode.MaximumWidth && _next == (1 << Width) - earlyChange)
        {
            Width++;
        }
    }

    /// <summary>Reports expansion beyond the caller's output limit.</summary>
    /// <returns>The format error.</returns>
    private static InvalidDataException OutputTooShort() => new("LZW expands past the output boundary.");
}
