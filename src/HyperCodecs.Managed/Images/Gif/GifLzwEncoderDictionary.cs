// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Gif;

/// <summary>Builds the GIF LZW transition dictionary and tracks the decoder's code width.</summary>
internal ref struct GifLzwEncoderDictionary
{
    /// <summary>The shift of a dictionary code above its 12-bit prefix and 8-bit suffix.</summary>
    private const int CodeShift = 20;

    /// <summary>The number of bits in a suffix index.</summary>
    private const int SuffixWidth = 8;

    /// <summary>The bits holding the prefix and suffix that identify an entry.</summary>
    private const uint KeyMask = (1U << CodeShift) - 1;

    /// <summary>The multiplier for mixing transition keys.</summary>
    private const uint HashMultiplier = 0x9E3779B1;

    /// <summary>The packed transition keys and their assigned code, with zero for empty slots.</summary>
    private readonly Span<uint> _transitions;

    /// <summary>The width immediately following a clear code.</summary>
    private readonly int _initialWidth;

    /// <summary>The mask that wraps probes to the start of the transition table.</summary>
    private readonly int _slotMask;

    /// <summary>The number of low hash bits not used by this table size.</summary>
    private readonly int _hashShift;

    /// <summary>The next unassigned dictionary code.</summary>
    private int _nextCode;

    /// <summary>The width used to emit the next code.</summary>
    private int _width;

    /// <summary>Initializes a new instance of the <see cref="GifLzwEncoderDictionary"/> struct.</summary>
    /// <param name="transitions">Scratch space for dictionary entries.</param>
    /// <param name="minimumWidth">The width stored before the data sub-blocks.</param>
    internal GifLzwEncoderDictionary(Span<uint> transitions, int minimumWidth)
    {
        _transitions = transitions;
        _initialWidth = minimumWidth + 1;
        _slotMask = transitions.Length - 1;
        _hashShift = BitOperations.LeadingZeroCount((uint)_slotMask);
        ClearCode = 1 << minimumWidth;
        Reset();
    }

    /// <summary>Gets the dictionary reset code.</summary>
    internal readonly int ClearCode { get; }

    /// <summary>Chooses a power-of-two table size that stays at most half full.</summary>
    /// <param name="pixels">The positive number of input indices.</param>
    /// <returns>The scratch space needed for the transition table.</returns>
    internal static int GetSlotCount(int pixels) =>
        (int)BitOperations.RoundUpToPowerOf2((uint)Math.Min(pixels, GifLzwDictionary.Capacity)) << 1;

    /// <summary>Appends a literal to a pending phrase, emitting the phrase if it cannot be extended.</summary>
    /// <param name="prefix">The pending phrase.</param>
    /// <param name="suffix">The next colour index.</param>
    /// <param name="output">The packed-code writer.</param>
    /// <returns>The pending phrase after adding the literal.</returns>
    internal int Append(int prefix, byte suffix, scoped ref GifEncoderBlocks output)
    {
        var key = ((uint)prefix << SuffixWidth) | suffix;
        ref var entry = ref FindEntry(key);
        if (entry != 0)
        {
            return (int)(entry >> CodeShift);
        }

        output.Write(prefix, _width);
        if (_nextCode == GifLzwDictionary.Capacity)
        {
            output.Write(ClearCode, _width);
            Reset();
        }
        else
        {
            entry = key | ((uint)_nextCode << CodeShift);
            AdvanceWidth();
            _nextCode++;
        }

        return suffix;
    }

    /// <summary>Emits the final phrase and the end-of-information code.</summary>
    /// <param name="prefix">The final pending phrase.</param>
    /// <param name="output">The packed-code writer.</param>
    internal void Finish(int prefix, scoped ref GifEncoderBlocks output)
    {
        output.Write(prefix, _width);

        // The decoder adds the previous transition upon receiving this final phrase, even
        // though the encoder has no further transition to add. The end code uses its new width.
        AdvanceWidth();
        output.Write(ClearCode + 1, _width);
    }

    /// <summary>Clears the dictionary and resets the code width.</summary>
    private void Reset()
    {
        _transitions.Clear();
        _width = _initialWidth;
        _nextCode = ClearCode + 1 + 1;
    }

    /// <summary>Grows the width after the code that caused the decoder to cross a power of two.</summary>
    private void AdvanceWidth()
    {
        // GIF89a Appendix F: the decoder adds the transition one code later than the encoder.
        if (_nextCode != GifLzwDictionary.Capacity && _nextCode == (1 << _width))
        {
            _width++;
        }
    }

    /// <summary>Finds a stored transition or the free slot in which to insert it.</summary>
    /// <param name="key">The phrase prefix and literal suffix.</param>
    /// <returns>A reference to the matching entry or empty slot.</returns>
    private readonly ref uint FindEntry(uint key)
    {
        var slot = (int)(unchecked(key * HashMultiplier) >> _hashShift);
        ref var entry = ref _transitions[slot];
        while (entry != 0 && (entry & KeyMask) != key)
        {
            slot = (slot + 1) & _slotMask;
            entry = ref _transitions[slot];
        }

        return ref entry;
    }
}
