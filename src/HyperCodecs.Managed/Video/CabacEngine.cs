// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs;

/// <summary>
/// The CABAC arithmetic decoding engine of clause 9.3.3.2 of ITU-T H.264 and clause 9.3.4.3 of ITU-T H.265, with the context states it decodes with.
/// The offset of the specification (9 bits) is kept with the bits that follow it, loaded 32 at a time: the value holds the offset in its high
/// bits and the buffered bits below it, and every comparison scales the range to match. This reads the data once for every 32 bits
/// decoded instead of once for every bin.
/// </summary>
internal ref struct CabacEngine
{
    /// <summary>The shift that spreads the sign of a 64 bit value over all of its bits.</summary>
    private const int MaskShift = 63;

    /// <summary>The slice data.</summary>
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>The context states: the probability state in the high bits and the most probable symbol in the low bit.</summary>
    private readonly Span<byte> _contexts;

    /// <summary>The offset, range and buffered bits for the active slice.</summary>
    private CabacRegisters _registers;

    /// <summary>Initializes a new instance of the <see cref="CabacEngine"/> struct and reads the first bits (clause 9.3.1.2).</summary>
    /// <param name="data">The slice data.</param>
    /// <param name="bitPosition">The index of the bit where arithmetic coded data starts.</param>
    /// <param name="contexts">The context states, already initialised.</param>
    internal CabacEngine(ReadOnlySpan<byte> data, long bitPosition, Span<byte> contexts)
    {
        _data = data;
        _contexts = contexts;
        Restart(bitPosition);
    }

    /// <summary>Gets the slice data the engine reads.</summary>
    internal readonly ReadOnlySpan<byte> Data => _data;

    /// <summary>Gets the index of the next bit the engine would read: the bits of the offset and the ones renormalisation has used.</summary>
    internal readonly long BitPosition => _registers.Loaded - _registers.Extra;

    /// <summary>Gets a value indicating whether the engine has read past the end of the data.</summary>
    internal readonly bool IsOverrun => BitPosition > (long)_data.Length * CabacArithmetic.ByteBits;

    /// <summary>Decodes one bin with a context (clause 9.3.3.2.1).</summary>
    /// <param name="contextIndex">The context index, not 276.</param>
    /// <returns>The bin, 0 or 1.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int DecodeDecision(int contextIndex)
    {
        var context = _contexts[contextIndex] & CabacArithmetic.ContextMask;
        var rangeLeastProbableSymbol = CabacArithmetic.LeastProbableRange(context, _registers.Range);
        var range = _registers.Range - rangeLeastProbableSymbol;
        var scaled = (ulong)range << _registers.Extra;

        // The bin is the less probable symbol when the value reaches the scaled range. The outcome of a bin cannot be predicted, so it
        // selects with a mask (all ones for the less probable symbol) instead of a branch that would be wrong about as often as it is right.
        var leastProbableSymbolMask = (long)(scaled - _registers.Value - 1) >> MaskShift;
        var intMask = (int)leastProbableSymbolMask;
        _registers = _registers with
        {
            Value = _registers.Value - (scaled & (ulong)leastProbableSymbolMask),
            Range = range ^ ((range ^ rangeLeastProbableSymbol) & intMask),
        };
        var afterMostProbableSymbol = CabacTables.ContextAfterMostProbableSymbol[context];
        _contexts[contextIndex] = (byte)(afterMostProbableSymbol ^ ((afterMostProbableSymbol ^ CabacTables.ContextAfterLeastProbableSymbol[context]) & intMask));
        Renormalize();
        return (context ^ intMask) & 1;
    }

    /// <summary>Decodes one bin that is as likely to be 0 as 1 (clause 9.3.3.2.3).</summary>
    /// <returns>The bin.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int DecodeBypass()
    {
        var bin = CabacArithmetic.Bypass(ref _registers);
        if (_registers.Extra < CabacArithmetic.MinimumExtra)
        {
            CabacArithmetic.Load(_data, ref _registers);
        }

        return bin;
    }

    /// <summary>Decodes the bin that tells the end of a slice or an I_PCM macroblock (clause 9.3.3.2.4).</summary>
    /// <returns>The bin; 1 means arithmetic decoding has ended.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int DecodeTerminate() => CabacArithmetic.Terminate(_data, ref _registers);

    /// <summary>Starts decoding again at a bit position, as after the samples of an I_PCM macroblock (clause 9.3.1.2).</summary>
    /// <param name="bitPosition">The index of the bit where arithmetic coded data resumes.</param>
    internal void Restart(long bitPosition) => _registers = CabacArithmetic.Start(_data, bitPosition);

    /// <summary>Doubles the range until it is at least 256, taking the bits that follow the offset into it (clause 9.3.3.2.2).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Renormalize()
    {
        if (CabacArithmetic.Renormalize(ref _registers))
        {
            CabacArithmetic.Load(_data, ref _registers);
        }
    }
}
