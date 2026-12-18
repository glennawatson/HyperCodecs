// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Enumerates a contiguous component range or a selection from its first 32 components.</summary>
/// <param name="mask">A zero mask selects the entire range.</param>
/// <param name="first">The first permitted component index.</param>
/// <param name="end">The exclusive component bound.</param>
internal readonly ref struct Jpeg2000ComponentRange(uint mask, int first, int end)
{
    /// <summary>Starts enumerating the selected components in codestream order.</summary>
    /// <returns>The mutable enumeration cursor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Enumerator GetEnumerator() => new(mask, first, end);

    /// <summary>Tracks the next component in the range.</summary>
    internal ref struct Enumerator
    {
        /// <summary>The exclusive end of an unmasked enumeration.</summary>
        private readonly int _end;

        /// <summary>The components that remain in a masked enumeration.</summary>
        private uint _remaining;

        /// <summary>Initializes a new instance of the <see cref="Enumerator"/> struct.</summary>
        /// <param name="mask">A zero mask selects every component, otherwise the iterator consumes its set bits.</param>
        /// <param name="first">The first allowed component.</param>
        /// <param name="end">The exclusive end of an unmasked enumeration.</param>
        internal Enumerator(uint mask, int first, int end)
        {
            Current = first - 1;
            _end = mask == 0 ? end : first;
            _remaining = mask & (uint.MaxValue << first);
        }

        /// <summary>Gets the current component index.</summary>
        internal int Current { get; private set; }

        /// <summary>Advances to the next selected component.</summary>
        /// <returns>Whether a component remains.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool MoveNext()
        {
            if (_remaining != 0)
            {
                Current = BitOperations.TrailingZeroCount(_remaining);
                _remaining &= _remaining - 1;
                return true;
            }

            Current++;
            return Current < _end;
        }
    }
}
