// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Tests;

/// <summary>Writes bits and counts them, so a test frame can be fitted to the room it has.</summary>
/// <param name="destination">Room for the bits and a few bytes more.</param>
internal ref struct Mp2TestBitSink(Span<byte> destination)
{
    /// <summary>The writer.</summary>
    private MostSignificantBitWriter _writer = new(destination);

    /// <summary>Gets the bits written.</summary>
    internal long Count { get; private set; }

    /// <summary>Writes a code.</summary>
    /// <param name="code">The code, in the low bits.</param>
    /// <param name="length">The bits in the code.</param>
    internal void Write(uint code, int length)
    {
        _writer.Write(code, length);
        Count += length;
    }

    /// <summary>Writes the last partial byte.</summary>
    internal void Complete() => _ = _writer.Complete();
}
