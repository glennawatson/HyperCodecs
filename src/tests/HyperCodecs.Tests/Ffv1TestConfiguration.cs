// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Writes an FFV1 version 3 configuration record from the values of its fields, whether or not the decoder accepts them.</summary>
internal sealed record Ffv1TestConfiguration
{
    /// <summary>The bytes the range writer collects before it hands them on.</summary>
    private const int WriteBatch = 256;

    /// <summary>The entropy coder that lists its own probability transitions.</summary>
    private const int CustomCoder = 2;

    /// <summary>The transitions after the first, which the custom coder lists.</summary>
    private const int TransitionCount = Ffv1RangeStates.StateCount - 1;

    /// <summary>The number of gradient tables in a quantization set.</summary>
    private const int TablesPerSet = 5;

    /// <summary>The runs of each table that give one context: a single run of the whole positive half.</summary>
    private static readonly int[] SingleRun = [Ffv1RangeStates.StateCount >> 1];

    /// <summary>Gets the version.</summary>
    internal int Version { get; init; } = 3;

    /// <summary>Gets the micro version.</summary>
    internal int MicroVersion { get; init; } = 4;

    /// <summary>Gets the entropy coder: 0 for Golomb-Rice, 1 for the range coder and 2 for the range coder with its own transitions.</summary>
    internal int Coder { get; init; } = 1;

    /// <summary>Gets the changes to the default transitions, written when the coder is 2.</summary>
    internal int[] TransitionChanges { get; init; } = new int[TransitionCount];

    /// <summary>Gets the color space.</summary>
    internal int ColorSpace { get; init; }

    /// <summary>Gets the depth as written, where zero means 8 bits.</summary>
    internal int Depth { get; init; } = 8;

    /// <summary>Gets a value indicating whether the chroma planes are coded.</summary>
    internal bool Chroma { get; init; }

    /// <summary>Gets the horizontal subsampling exponent.</summary>
    internal int Horizontal { get; init; }

    /// <summary>Gets the vertical subsampling exponent.</summary>
    internal int Vertical { get; init; }

    /// <summary>Gets a value indicating whether an extra plane is declared.</summary>
    internal bool ExtraPlane { get; init; }

    /// <summary>Gets the slice columns.</summary>
    internal int Columns { get; init; } = 1;

    /// <summary>Gets the slice rows.</summary>
    internal int Rows { get; init; } = 1;

    /// <summary>Gets the number of quantization sets as written.</summary>
    internal int SetCount { get; init; } = 1;

    /// <summary>Gets the run lengths of every table of every set.</summary>
    internal int[] Runs { get; init; } = SingleRun;

    /// <summary>Gets the changes to the initial states of each set; a null entry says the set keeps the default states.</summary>
    internal int[]?[] InitialStates { get; init; } = [null];

    /// <summary>Gets the slice checksum flag.</summary>
    internal int Parity { get; init; } = 1;

    /// <summary>Gets the intra only flag.</summary>
    internal int Intra { get; init; } = 1;

    /// <summary>Gets the number of bytes to keep of the record before its checksum, or a negative number to keep all of it.</summary>
    internal int Keep { get; init; } = -1;

    /// <summary>Writes the changes to the initial states of one set.</summary>
    /// <param name="coder">The range writer.</param>
    /// <param name="changes">The change of each state from the state a row of contexts above it.</param>
    internal static void WriteInitialStates(ref Ffv1RangeWriter coder, int[] changes)
    {
        Span<byte> models = stackalloc byte[Ffv1RangeStates.SymbolContexts * Ffv1RangeStates.SymbolContexts];
        models.Fill(Ffv1RangeStates.Initial);
        for (var index = 0; index < changes.Length; index++)
        {
            coder.WriteInteger(models.Slice((index % Ffv1RangeStates.SymbolContexts) * Ffv1RangeStates.SymbolContexts, Ffv1RangeStates.SymbolContexts), changes[index], signed: true);
        }
    }

    /// <summary>Writes the record and its checksum.</summary>
    /// <returns>The record.</returns>
    internal byte[] Build()
    {
        var destination = new ArrayBufferWriter<byte>();
        Span<byte> buffer = stackalloc byte[WriteBatch];
        var coder = new Ffv1RangeWriter(destination, buffer);
        WriteFields(ref coder);
        coder.Finish();
        var body = destination.WrittenSpan.ToArray();
        return Ffv1TestSeal.Configuration(Keep < 0 ? body : body[..Math.Min(Keep, body.Length)]);
    }

    /// <summary>Writes every field in the order the decoder reads them.</summary>
    /// <param name="coder">The range writer.</param>
    private void WriteFields(ref Ffv1RangeWriter coder)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        coder.WriteInteger(states, Version, signed: false);
        coder.WriteInteger(states, MicroVersion, signed: false);
        coder.WriteInteger(states, Coder, signed: false);
        if (Coder == CustomCoder)
        {
            foreach (var change in TransitionChanges)
            {
                coder.WriteInteger(states, change, signed: true);
            }
        }

        coder.WriteInteger(states, ColorSpace, signed: false);
        coder.WriteInteger(states, Depth, signed: false);
        coder.WriteBit(ref states[0], Chroma);
        coder.WriteInteger(states, Horizontal, signed: false);
        coder.WriteInteger(states, Vertical, signed: false);
        coder.WriteBit(ref states[0], ExtraPlane);
        coder.WriteInteger(states, Columns - 1, signed: false);
        coder.WriteInteger(states, Rows - 1, signed: false);
        coder.WriteInteger(states, SetCount, signed: false);
        for (var set = 0; set < SetCount; set++)
        {
            WriteTables(ref coder);
        }

        foreach (var initial in InitialStates)
        {
            coder.WriteBit(ref states[0], initial is not null);
            if (initial is not null)
            {
                WriteInitialStates(ref coder, initial);
            }
        }

        coder.WriteInteger(states, Parity, signed: false);
        coder.WriteInteger(states, Intra, signed: false);
    }

    /// <summary>Writes the five gradient tables of one set.</summary>
    /// <param name="coder">The range writer.</param>
    private void WriteTables(ref Ffv1RangeWriter coder)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        for (var table = 0; table < TablesPerSet; table++)
        {
            states.Fill(Ffv1RangeStates.Initial);
            foreach (var run in Runs)
            {
                coder.WriteInteger(states, run - 1, signed: false);
            }
        }
    }
}
