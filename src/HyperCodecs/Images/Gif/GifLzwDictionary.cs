// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Gif;

/// <summary>Tracks the variable-width dictionary implemented by GIF LZW.</summary>
internal ref struct GifLzwDictionary
{
    /// <summary>The number of entries in the largest dictionary.</summary>
    internal const int Capacity = 1 << MaximumWidth;

    /// <summary>The maximum width of an LZW code.</summary>
    private const int MaximumWidth = 12;

    /// <summary>The preceding code of each occupied dictionary entry.</summary>
    private readonly Span<ushort> _prefixes;

    /// <summary>The final colour index of each occupied dictionary entry.</summary>
    private readonly Span<byte> _suffixes;

    /// <summary>The initial code width, including the clear and end codes.</summary>
    private readonly int _initialWidth;

    /// <summary>The first code available for dictionary entries.</summary>
    private readonly int _firstEntry;

    /// <summary>Whether to recover a nonliteral first code as palette index zero.</summary>
    private readonly bool _recover;

    /// <summary>The next available code.</summary>
    private int _nextEntry;

    /// <summary>The end of the initialized prefix and suffix slots across all dictionary resets.</summary>
    private int _initializedEntryEnd;

    /// <summary>The previous code before adding a new entry.</summary>
    private int _previous;

    /// <summary>The first colour index of the previous code.</summary>
    private int _previousFirst;

    /// <summary>Initializes a new instance of the <see cref="GifLzwDictionary"/> struct.</summary>
    /// <param name="minimumWidth">The width of a literal colour index.</param>
    /// <param name="prefixes">Scratch space for dictionary prefixes.</param>
    /// <param name="suffixes">Scratch space for dictionary suffixes.</param>
    /// <param name="recover">Whether to recover a nonliteral first code.</param>
    internal GifLzwDictionary(int minimumWidth, Span<ushort> prefixes, Span<byte> suffixes, bool recover)
    {
        _prefixes = prefixes;
        _suffixes = suffixes;
        _initialWidth = minimumWidth + 1;
        ClearCode = 1 << minimumWidth;
        _firstEntry = EndCode + 1;
        _recover = recover;
        _initializedEntryEnd = recover ? _firstEntry : Capacity;
        Clear();
    }

    /// <summary>Gets the dictionary reset code, immediately above the literal colours.</summary>
    internal readonly int ClearCode { get; }

    /// <summary>Gets the end-of-information code.</summary>
    internal readonly int EndCode => ClearCode + 1;

    /// <summary>Gets the current code width, including the control codes.</summary>
    internal int Width { readonly get; private set; }

    /// <summary>Resets the dictionary without clearing slots that will be overwritten.</summary>
    internal void Clear()
    {
        _initializedEntryEnd = Math.Max(_initializedEntryEnd, _nextEntry);
        _nextEntry = _firstEntry;
        _previous = -1;
        Width = _initialWidth;
    }

    /// <summary>Writes one literal or dictionary code, and adds the newly recognised entry.</summary>
    /// <typeparam name="TPixel">The packed destination pixel type.</typeparam>
    /// <param name="code">The literal or dictionary code.</param>
    /// <param name="reversed">Scratch space for a dictionary string.</param>
    /// <param name="pixels">The output canvas cursor.</param>
    internal void Decode<TPixel>(int code, Span<byte> reversed, scoped ref GifPixels<TPixel> pixels)
        where TPixel : unmanaged
    {
        var first = code;
        if (code < ClearCode)
        {
            pixels.Write(code);
        }
        else if (_recover && _previous < 0)
        {
            InitializeUnwrittenEntries();
            pixels.Write(0);
        }
        else
        {
            first = Expand(code, reversed, ref pixels);
        }

        Remember(code, first);
    }

    /// <summary>Supplies zero entries only when a recovered leading code could read an unwritten slot.</summary>
    private void InitializeUnwrittenEntries()
    {
        var initializedEnd = Math.Max(_initializedEntryEnd, _nextEntry);
        _prefixes[initializedEnd..].Clear();
        _suffixes[initializedEnd..].Clear();
        _initializedEntryEnd = Capacity;
    }

    /// <summary>Follows dictionary prefixes, then writes the completed string in order.</summary>
    /// <typeparam name="TPixel">The packed destination pixel type.</typeparam>
    /// <param name="code">The dictionary code.</param>
    /// <param name="reversed">Scratch space for the reversed string.</param>
    /// <param name="pixels">The output canvas cursor.</param>
    /// <returns>The first palette index in the string.</returns>
    /// <exception cref="InvalidDataException">The code is not defined by the dictionary.</exception>
    private readonly int Expand<TPixel>(int code, Span<byte> reversed, scoped ref GifPixels<TPixel> pixels)
        where TPixel : unmanaged
    {
        var length = 0;
        if (code >= _nextEntry)
        {
            if (code != _nextEntry || _previous < 0)
            {
                throw new InvalidDataException("Invalid GIF LZW dictionary reference.");
            }

            // The encoder can refer to the entry that the decoder is about to add.
            reversed[0] = (byte)_previousFirst;
            length = 1;
            code = _previous;
        }

        while (code >= _firstEntry)
        {
            if ((uint)length >= (uint)(reversed.Length - 1))
            {
                throw new InvalidDataException("GIF LZW dictionary string exceeds the table capacity.");
            }

            reversed[length] = _suffixes[code];
            length++;
            code = _prefixes[code];
        }

        reversed[length] = (byte)code;
        pixels.WriteReversed(reversed[..(length + 1)]);
        return code;
    }

    /// <summary>Adds the previous string followed by the first symbol of the present string, if there is room.</summary>
    /// <param name="code">The code of the present string.</param>
    /// <param name="first">Its first palette index.</param>
    private void Remember(int code, int first)
    {
        if (_previous >= 0 && _nextEntry < Capacity)
        {
            _prefixes[_nextEntry] = (ushort)_previous;
            _suffixes[_nextEntry] = (byte)first;
            _nextEntry++;
            if (_nextEntry == 1 << Width && Width < MaximumWidth)
            {
                Width++;
            }
        }

        _previous = code;
        _previousFirst = first;
    }
}
