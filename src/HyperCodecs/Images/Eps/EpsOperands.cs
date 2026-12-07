// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Eps;

/// <summary>The numeric operand stack for the supported drawing commands.</summary>
/// <param name="storage">Space for pending operands.</param>
internal ref struct EpsOperands(Span<float> storage)
{
    /// <summary>Storage for pending operands.</summary>
    private readonly Span<float> _storage = storage;

    /// <summary>The number of pending operands.</summary>
    private int _count;

    /// <summary>Gets a value indicating whether all numeric operands were consumed.</summary>
    internal readonly bool IsEmpty => _count == 0;

    /// <summary>Pushes one literal onto the bounded operand stack.</summary>
    /// <param name="value">The parsed real number.</param>
    /// <exception cref="NotSupportedException">The operand stack exceeds its supported size.</exception>
    internal void Push(float value)
    {
        if (_count == _storage.Length)
        {
            throw new NotSupportedException("The EPS operand stack exceeded its supported size.");
        }

        _storage[_count] = value;
        _count++;
    }

    /// <summary>Pops the last numeric operand.</summary>
    /// <returns>The most recent operand.</returns>
    /// <exception cref="InvalidDataException">The operator is missing an operand.</exception>
    internal float Pop()
    {
        if (_count == 0)
        {
            throw new InvalidDataException("A PostScript drawing operator is missing an operand.");
        }

        _count--;
        return _storage[_count];
    }

    /// <summary>Pops an x-y coordinate pair in PostScript order.</summary>
    /// <returns>The point or vector supplied by the document.</returns>
    internal Vector2 PopPoint()
    {
        var y = Pop();
        return new(Pop(), y);
    }
}
