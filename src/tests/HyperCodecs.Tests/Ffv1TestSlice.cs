// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Writes an FFV1 slice from the values of its header, followed by filler that the decoder reads as plane data.</summary>
internal sealed record Ffv1TestSlice
{
    /// <summary>The bytes the range writer collects before it hands them on.</summary>
    private const int WriteBatch = 256;

    /// <summary>The number of values of a yes or no choice.</summary>
    private const int Either = 2;

    /// <summary>The seed of the filler bits.</summary>
    private const int FillerSeed = 7;

    /// <summary>Gets the keyframe flag, written when the slice is the first one the decoder reads; null leaves it out.</summary>
    internal bool? Keyframe { get; init; }

    /// <summary>Gets the first column of the slice in the grid.</summary>
    internal int Column { get; init; }

    /// <summary>Gets the first row of the slice in the grid.</summary>
    internal int Row { get; init; }

    /// <summary>Gets the columns the slice covers.</summary>
    internal int Columns { get; init; } = 1;

    /// <summary>Gets the rows the slice covers.</summary>
    internal int Rows { get; init; } = 1;

    /// <summary>Gets the quantization set of the luma plane.</summary>
    internal int Luma { get; init; }

    /// <summary>Gets the quantization set of the chroma planes.</summary>
    internal int Chroma { get; init; }

    /// <summary>Gets the picture structure.</summary>
    internal int Structure { get; init; }

    /// <summary>Gets the number of filler bits after the header.</summary>
    internal int Filler { get; init; } = 6_000;

    /// <summary>Writes the packet of slices; the decoder reads them in the order they are written.</summary>
    /// <param name="slices">The slices in the order they are written.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Packet(params Ffv1TestSlice[] slices)
    {
        List<byte> packet = [];
        foreach (var slice in slices)
        {
            packet.AddRange(Ffv1TestSeal.Slice(slice.Build()));
        }

        return [.. packet];
    }

    /// <summary>Writes the bytes of the slice before its footer.</summary>
    /// <returns>The bytes.</returns>
    internal byte[] Build()
    {
        var destination = new ArrayBufferWriter<byte>();
        Span<byte> buffer = stackalloc byte[WriteBatch];
        var coder = new Ffv1RangeWriter(destination, buffer);
        if (Keyframe is { } keyframe)
        {
            var state = Ffv1RangeStates.Initial;
            coder.WriteBit(ref state, keyframe);
        }

        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        coder.WriteInteger(states, Column, signed: false);
        coder.WriteInteger(states, Row, signed: false);
        coder.WriteInteger(states, Columns - 1, signed: false);
        coder.WriteInteger(states, Rows - 1, signed: false);
        coder.WriteInteger(states, Luma, signed: false);
        coder.WriteInteger(states, Chroma, signed: false);
        coder.WriteInteger(states, Structure, signed: false);
        coder.WriteInteger(states, 0, signed: false);
        coder.WriteInteger(states, 0, signed: false);
        var random = new SeededRandom(FillerSeed);
        var fillerState = Ffv1RangeStates.Initial;
        for (var bit = 0; bit < Filler; bit++)
        {
            coder.WriteBit(ref fillerState, random.Next(Either) == 0);
        }

        coder.Finish();
        return destination.WrittenSpan.ToArray();
    }
}
