// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Enumerates the recognised colour specifications in the selected header, in file order.</summary>
[DebuggerDisplay("{Current.Method}, remaining {_remaining.Length} bytes")]
public ref struct Jpeg2000ColorSpecifications
{
    /// <summary>The JP2 header or JPX colour group's original box sequence.</summary>
    private readonly ReadOnlySpan<byte> _group;

    /// <summary>The cancellation token for colour discovery.</summary>
    private readonly CancellationToken _token;

    /// <summary>Whether the JPX methods and payloads apply.</summary>
    private readonly bool _jpx;

    /// <summary>Whether the JPH methods apply.</summary>
    private readonly bool _jph;

    /// <summary>The unvisited part of the group.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000ColorSpecifications"/> struct.</summary>
    /// <param name="group">The selected header or colour group payload.</param>
    /// <param name="jpx">Whether the JPX methods apply.</param>
    /// <param name="jph">Whether the JPH methods of T.814 D.4 apply.</param>
    /// <param name="token">Cancels enumeration.</param>
    internal Jpeg2000ColorSpecifications(ReadOnlySpan<byte> group, bool jpx, bool jph, CancellationToken token)
    {
        _group = group;
        _remaining = group;
        _token = token;
        _jpx = jpx;
        _jph = jph;
    }

    /// <summary>Gets the current description, which borrows the source bytes.</summary>
    public Jpeg2000ColorSpecification Current { get; private set; }

    /// <summary>Starts a fresh scan of the descriptions.</summary>
    /// <returns>An enumerator for the colour declarations.</returns>
    public readonly Jpeg2000ColorSpecifications GetEnumerator() => new(_group, _jpx, _jph, _token);

    /// <summary>Advances to the next recognised declaration.</summary>
    /// <returns>Whether a description was found.</returns>
    /// <exception cref="InvalidDataException">A recognised declaration has an invalid payload.</exception>
    public bool MoveNext()
    {
        const uint ColorBox = 0x636F6C72;
        while (!_remaining.IsEmpty)
        {
            _token.ThrowIfCancellationRequested();
            var payload = Jp2Boxes.ReadBox(ref _remaining, out var type);
            if (type != ColorBox)
            {
                continue;
            }

            var description = Jpeg2000ColorSpecification.Read(payload, _jpx, _jph);
            if (description.Method == Jpeg2000ColorMethod.None)
            {
                continue;
            }

            Current = description;
            return true;
        }

        Current = default;
        return false;
    }
}
