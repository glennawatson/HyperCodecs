// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>
/// The CABAC arithmetic decoding engine of clause 9.3.3.2 of ITU-T H.264, with the context states it decodes with, in a form the slice
/// decoder can keep between macroblocks. The offset is kept with the bits that follow it, loaded 32 at a time.
/// </summary>
[DebuggerDisplay("H264FullCabacEngine: bit {BitPosition}")]
internal sealed class H264FullContextAdaptiveBinaryArithmeticCodingEngine
{
    /// <summary>The slice data.</summary>
    private byte[] _data = [];

    /// <summary>The number of bytes of the slice data.</summary>
    private int _length;

    /// <summary>The offset, range and buffered bits for the active slice.</summary>
    private CabacRegisters _registers;

    /// <summary>Gets the context states: the probability state in the high bits and the most probable symbol in the low bit.</summary>
    internal byte[] Contexts { get; } = new byte[H264ContextAdaptiveBinaryArithmeticCodingContexts.Count];

    /// <summary>Gets the index of the next bit the engine would read.</summary>
    internal long BitPosition => _registers.Loaded - _registers.Extra;

    /// <summary>Gets a value indicating whether the engine has read past the end of the data.</summary>
    internal bool IsOverrun => BitPosition > (long)_length * CabacArithmetic.ByteBits;

    /// <summary>Gets the slice data the engine reads.</summary>
    internal byte[] Data => _data;

    /// <summary>Gets the number of bytes of the slice data.</summary>
    internal int Length => _length;

    /// <summary>Starts decoding a slice's data.</summary>
    /// <param name="data">The payload of the slice.</param>
    /// <param name="length">The bytes of the payload.</param>
    /// <param name="bitPosition">The index of the bit where arithmetic coded data starts.</param>
    internal void Start(byte[] data, int length, long bitPosition)
    {
        _data = data;
        _length = length;
        Restart(bitPosition);
    }

    /// <summary>Decodes one bin with a context.</summary>
    /// <param name="contextIndex">The context index, not 276.</param>
    /// <returns>The bin, 0 or 1.</returns>
    internal int DecodeDecision(int contextIndex)
    {
        var context = Contexts[contextIndex] & CabacArithmetic.ContextMask;
        var rangeLeastProbableSymbol = CabacArithmetic.LeastProbableRange(context, _registers.Range);
        var range = _registers.Range - rangeLeastProbableSymbol;
        var scaled = (ulong)range << _registers.Extra;
        if (_registers.Value >= scaled)
        {
            _registers = _registers with { Value = _registers.Value - scaled, Range = rangeLeastProbableSymbol };
            Contexts[contextIndex] = CabacTables.ContextAfterLeastProbableSymbol[context];
            Renormalize();
            return (context & 1) ^ 1;
        }

        _registers = _registers with { Range = range };
        Contexts[contextIndex] = CabacTables.ContextAfterMostProbableSymbol[context];
        Renormalize();
        return context & 1;
    }

    /// <summary>Decodes one bin that is as likely to be 0 as 1.</summary>
    /// <returns>The bin.</returns>
    internal int DecodeBypass()
    {
        var bin = CabacArithmetic.Bypass(ref _registers);
        if (_registers.Extra < CabacArithmetic.MinimumExtra)
        {
            CabacArithmetic.Load(_data.AsSpan(0, _length), ref _registers);
        }

        return bin;
    }

    /// <summary>Decodes the bin that tells the end of a slice or an I_PCM macroblock.</summary>
    /// <returns>The bin; 1 means arithmetic decoding has ended.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int DecodeTerminate() => CabacArithmetic.Terminate(_data.AsSpan(0, _length), ref _registers);

    /// <summary>Starts decoding again at a bit position, as after the samples of an I_PCM macroblock.</summary>
    /// <param name="bitPosition">The index of the bit where arithmetic coded data resumes.</param>
    internal void Restart(long bitPosition) => _registers = CabacArithmetic.Start(_data.AsSpan(0, _length), bitPosition);

    /// <summary>Doubles the range until it is at least 256, taking the bits that follow the offset into it.</summary>
    private void Renormalize()
    {
        if (CabacArithmetic.Renormalize(ref _registers))
        {
            CabacArithmetic.Load(_data.AsSpan(0, _length), ref _registers);
        }
    }
}
