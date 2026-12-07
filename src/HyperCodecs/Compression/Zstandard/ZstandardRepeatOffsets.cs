// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Retains the three offsets used by the repeat codes in RFC 8878 §3.1.1.5.</summary>
internal ref struct ZstandardRepeatOffsets
{
    /// <summary>The number of codes reserved for repeats.</summary>
    private const int Count = 3;

    /// <summary>The selector for the second most recent offset.</summary>
    private const int Second = 2;

    /// <summary>The first fallback offset after the most recent one.</summary>
    private const int InitialSecond = 4;

    /// <summary>The least recent fallback offset.</summary>
    private const int InitialThird = 8;

    /// <summary>The last used match offset.</summary>
    private uint _mostRecent;

    /// <summary>The next most recently used offset.</summary>
    private uint _secondMostRecent;

    /// <summary>The least recently used offset in the history.</summary>
    private uint _thirdMostRecent;

    /// <summary>Creates the initial history for a frame that has no external dictionary.</summary>
    /// <returns>The initial repeat-offset values.</returns>
    internal static ZstandardRepeatOffsets ForFrame() => new() { _mostRecent = 1, _secondMostRecent = InitialSecond, _thirdMostRecent = InitialThird };

    /// <summary>Resolves a code and updates the recency order of the stored offsets.</summary>
    /// <param name="offsetValue">The offset value read from the compressed sequence.</param>
    /// <param name="literalLength">The number of literals copied before the match.</param>
    /// <returns>The exact distance to copy from, before range validation.</returns>
    internal uint Resolve(uint offsetValue, int literalLength)
    {
        if (offsetValue > Count)
        {
            return Insert(offsetValue - Count);
        }

        var selection = literalLength == 0 ? offsetValue + 1 : offsetValue;
        return selection switch
        {
            1 => _mostRecent,
            Second => UseSecond(),
            Count => Insert(_thirdMostRecent),
            _ => Insert(_mostRecent - 1),
        };
    }

    /// <summary>Places the second offset first, without changing the third.</summary>
    /// <returns>The new most recent offset.</returns>
    private uint UseSecond()
    {
        var previous = _mostRecent;
        _mostRecent = _secondMostRecent;
        _secondMostRecent = previous;
        return _mostRecent;
    }

    /// <summary>Places an offset first and shifts the former two entries back.</summary>
    /// <param name="offset">The newly used offset.</param>
    /// <returns>The new most recent offset.</returns>
    private uint Insert(uint offset)
    {
        _thirdMostRecent = _secondMostRecent;
        _secondMostRecent = _mostRecent;
        _mostRecent = offset;
        return offset;
    }
}
