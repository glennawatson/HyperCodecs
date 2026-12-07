// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>A bounded stack of saved WMF drawing contexts.</summary>
internal ref struct WmfSavedContexts
{
    /// <summary>The storage for the saved contexts.</summary>
    private readonly Span<WmfContext> _values;

    /// <summary>The number of saved levels.</summary>
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="WmfSavedContexts"/> struct.</summary>
    /// <param name="values">The storage for the maximum supported depth.</param>
    internal WmfSavedContexts(Span<WmfContext> values) => _values = values;

    /// <summary>Saves a drawing context at the next level.</summary>
    /// <param name="context">The current drawing state.</param>
    /// <exception cref="NotSupportedException">The stack reached its supported depth.</exception>
    internal void Save(in WmfContext context)
    {
        if (_count == _values.Length)
        {
            throw new NotSupportedException("The WMF has too many nested SaveDC records.");
        }

        _values[_count] = context;
        _count++;
    }

    /// <summary>Restores a positive saved level or a negative relative level, discarding that level and all later saves.</summary>
    /// <param name="level">The one-based or relative saved level.</param>
    /// <returns>The restored drawing state.</returns>
    /// <exception cref="InvalidDataException">The level was not saved or was already discarded.</exception>
    internal WmfContext Restore(short level)
    {
        var index = level < 0 ? _count + level : level - 1;
        if (index < 0 || index >= _count)
        {
            throw new InvalidDataException("A WMF RestoreDC record references an unavailable drawing context.");
        }

        _count = index;
        return _values[index];
    }
}
