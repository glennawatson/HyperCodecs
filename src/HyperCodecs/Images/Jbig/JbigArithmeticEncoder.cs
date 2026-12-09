// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig;

/// <summary>Encodes a binary stripe with the T.82 arithmetic coder.</summary>
internal ref struct JbigArithmeticEncoder
{
    /// <summary>The number of bits left before the first byte and its carry are known.</summary>
    private const int InitialBits = 11;

    /// <summary>The number of bits supplied by each ordinary byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The position of the next code byte, including a possible carry.</summary>
    private const int CodeByteShift = 19;

    /// <summary>The bits retained in the code register after emitting a byte.</summary>
    private const uint CodeByteMask = (1U << CodeByteShift) - 1;

    /// <summary>The carry position after byte-aligning the final code register.</summary>
    private const uint CarryBit = 0x0800_0000;

    /// <summary>The boundary mask used to choose a final code value with trailing zero bits.</summary>
    private const uint FinalCodeMask = 0xffff_0000;

    /// <summary>The stripe model carried across normal stripe ends.</summary>
    private readonly Span<byte> _states;

    /// <summary>The staged protected stripe data.</summary>
    private JbigStripeWriter _output;

    /// <summary>The current code interval width.</summary>
    private uint _interval;

    /// <summary>The code register for the current interval.</summary>
    private uint _code;

    /// <summary>The remaining shifts before resolving the next code byte.</summary>
    private int _bits;

    /// <summary>The first buffered byte that may receive a carry.</summary>
    private byte _pending;

    /// <summary>The following tentative FF bytes that may turn into zeros on a carry.</summary>
    private int _stacked;

    /// <summary>Initializes a new instance of the <see cref="JbigArithmeticEncoder"/> struct.</summary>
    /// <param name="output">The protected payload writer for the stripe.</param>
    /// <param name="states">The probability model, cleared only at the start of its layer or after a reset marker.</param>
    internal JbigArithmeticEncoder(JbigStripeWriter output, Span<byte> states)
    {
        _output = output;
        _states = states;
        _interval = JbigTables.NormalizedInterval << 1;
        _bits = InitialBits;
    }

    /// <summary>Writes a binary decision and updates the probability state.</summary>
    /// <param name="context">The model context of the bit.</param>
    /// <param name="value">The bit to encode, either zero or one.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(int context, int value)
    {
        ref var state = ref _states[context];
        var moreProbableSymbol = state & JbigTables.SymbolBit;
        var entry = JbigTables.ProbabilityStates[state & JbigTables.StateMask];
        var lessProbableSymbol = entry >> JbigTables.IntervalShift;
        _interval -= lessProbableSymbol;
        var isMoreProbableSymbol = (value == 0) == (moreProbableSymbol == 0);
        if (isMoreProbableSymbol && _interval >= JbigTables.NormalizedInterval)
        {
            return;
        }

        // The lower sub-interval is the more probable symbol unless the smaller expected width requires an exchange.
        if (isMoreProbableSymbol == (_interval < lessProbableSymbol))
        {
            _code += _interval;
            _interval = lessProbableSymbol;
        }

        var transition = isMoreProbableSymbol ? (byte)(entry >> JbigTables.MoreProbableSymbolShift) : (byte)entry;
        state = (byte)(moreProbableSymbol ^ transition);
        Normalize();
    }

    /// <summary>Completes the arithmetic payload before the stripe termination marker.</summary>
    internal void Finish()
    {
        // T.82 Figures 29 and 30: select the final interval value and resolve the remaining carry.
        var rounded = (_code + _interval - 1) & FinalCodeMask;
        var finalCode = rounded < _code ? rounded + JbigTables.NormalizedInterval : rounded;
        var aligned = finalCode << _bits;
        ResolvePending(aligned >= CarryBit);
        _output.Write((byte)(aligned >> CodeByteShift));
        _output.Write((byte)(aligned >> (CodeByteShift - ByteBits)));
        _output.Finish();
    }

    /// <summary>Restores a normalized interval while releasing settled output bytes.</summary>
    private void Normalize()
    {
        while (_interval < JbigTables.NormalizedInterval)
        {
            _interval <<= 1;
            _code <<= 1;
            _bits--;
            if (_bits != 0)
            {
                continue;
            }

            EmitCodeByte();
        }
    }

    /// <summary>Either stacks a tentative FF or resolves the pending byte and its stack.</summary>
    private void EmitCodeByte()
    {
        var next = _code >> CodeByteShift;
        _code &= CodeByteMask;
        _bits = ByteBits;
        if (next == byte.MaxValue)
        {
            _stacked++;
            return;
        }

        ResolvePending(next > byte.MaxValue);
        _pending = (byte)next;
    }

    /// <summary>Emits the delayed byte and resolves all following tentative FF bytes.</summary>
    /// <param name="carry">Whether the delayed byte must be incremented.</param>
    private void ResolvePending(bool carry)
    {
        // Cor.1 corrects Figure 30: increment the delayed byte only when there is a carry.
        if (carry)
        {
            _output.Write((byte)(_pending + 1));
            _output.StageZeros(_stacked);
        }
        else
        {
            _output.Write(_pending);
            for (var index = 0; index < _stacked; index++)
            {
                _output.Write(JbigMarkers.Escape);
            }
        }

        _stacked = 0;
    }
}
