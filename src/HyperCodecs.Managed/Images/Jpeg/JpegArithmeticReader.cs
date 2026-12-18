// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes adaptive binary decisions using the T.81 Annex D arithmetic coder.</summary>
internal ref struct JpegArithmeticReader
{
    /// <summary>The bits carried by one compressed byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of fractional bits in the decoder code register.</summary>
    private const int FractionBits = 16;

    /// <summary>The full probability interval at the start of an entropy segment.</summary>
    private const int FullInterval = 0x10000;

    /// <summary>The lower bound on a normalized interval.</summary>
    private const int NormalizedInterval = 0x8000;

    /// <summary>The bit position of a context's most probable decision.</summary>
    private const int MostProbableBit = 7;

    /// <summary>The context mask retaining only the most probable decision.</summary>
    private const int MostProbableMask = 1 << MostProbableBit;

    /// <summary>The context mask retaining the probability state index.</summary>
    private const int StateMask = MostProbableMask - 1;

    /// <summary>The original source length, including bytes following the scan.</summary>
    private readonly int _length;

    /// <summary>The input following the bytes loaded into the code register.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>The current interval size after subdivision and renormalization.</summary>
    private int _interval;

    /// <summary>The offset into the interval in Q16 fixed point.</summary>
    private uint _code;

    /// <summary>The bits available to shift into the integer part of the code register.</summary>
    private int _available;

    /// <summary>Initializes a new instance of the <see cref="JpegArithmeticReader"/> struct.</summary>
    /// <param name="source">The entropy segment including the next marker.</param>
    internal JpegArithmeticReader(ReadOnlySpan<byte> source)
    {
        _length = source.Length;
        _remaining = source;
        Initialize();
    }

    /// <summary>Gets the number of consumed bytes before the unread marker or input.</summary>
    internal readonly int Consumed => _length - _remaining.Length;

    /// <summary>Decodes one decision and updates the selected context when the interval renormalizes.</summary>
    /// <param name="context">The probability state and most probable decision for this bin.</param>
    /// <returns>The decoded binary decision.</returns>
    internal int Read(scoped ref byte context)
    {
        var probability = JpegArithmeticProbabilities.States[context & StateMask];
        var probabilityEstimate = (int)(probability >> FractionBits);
        var lowerInterval = _interval - probabilityEstimate;
        var boundary = (uint)lowerInterval << FractionBits;
        var upper = _code >= boundary;
        var mostProbable = context >> MostProbableBit;

        // D.2.4: An MPS interval that remains normalized leaves its context unchanged.
        if (!upper && lowerInterval >= NormalizedInterval)
        {
            _interval = lowerInterval;
            return mostProbable;
        }

        _interval = upper ? probabilityEstimate : lowerInterval;
        if (upper)
        {
            _code -= boundary;
        }

        var leastProbable = upper != (lowerInterval < probabilityEstimate);
        var next = leastProbable ? probability : probability >> ByteBits;
        context = (byte)((context & MostProbableMask) ^ (next & byte.MaxValue));
        Renormalize();
        return leastProbable ? mostProbable ^ 1 : mostProbable;
    }

    /// <summary>Positions the reader at the next entropy boundary marker without consuming it.</summary>
    /// <param name="cancellationToken">Cancels the marker search.</param>
    /// <exception cref="InvalidDataException">The entropy segment ends without a marker.</exception>
    internal void Finish(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var prefix = _remaining.IndexOf(byte.MaxValue);
            if (prefix < 0 || prefix == _remaining.Length - 1)
            {
                throw new InvalidDataException("Missing marker after JPEG arithmetic entropy data.");
            }

            _remaining = _remaining[prefix..];
            if (_remaining[1] != 0)
            {
                return;
            }

            _remaining = _remaining[sizeof(ushort)..];
        }
    }

    /// <summary>Consumes the next restart marker and begins a fresh arithmetic interval.</summary>
    /// <param name="index">The expected restart sequence index.</param>
    /// <param name="cancellationToken">Cancels the marker search.</param>
    /// <exception cref="InvalidDataException">The restart marker is absent or out of sequence.</exception>
    internal void Restart(int index, CancellationToken cancellationToken)
    {
        Finish(cancellationToken);
        if (JpegHeader.ReadMarker(ref _remaining) != JpegMarker.DefineRestart0 + index)
        {
            throw new InvalidDataException("Invalid JPEG arithmetic restart marker sequence.");
        }

        Initialize();
    }

    /// <summary>Starts with two compressed bytes in the integer code register and no pending bits.</summary>
    private void Initialize()
    {
        _interval = FullInterval;
        _available = 0;
        var first = (uint)ReadInput();
        _code = ((first << ByteBits) | ReadInput()) << FractionBits;
    }

    /// <summary>Renormalizes the interval and code register in step (T.81 D.2.6).</summary>
    private void Renormalize()
    {
        while (_interval < NormalizedInterval)
        {
            if (_available == 0)
            {
                _code |= (uint)ReadInput() << ByteBits;
                _available = ByteBits;
            }

            _interval <<= 1;
            _code <<= 1;
            _available--;
        }
    }

    /// <summary>Loads one compressed byte, ignoring stuffing and supplying zero at a marker.</summary>
    /// <returns>The next arithmetic data byte or an implicit zero.</returns>
    /// <exception cref="InvalidDataException">A compressed byte or marker is truncated.</exception>
    private byte ReadInput()
    {
        if (_remaining.IsEmpty)
        {
            throw new InvalidDataException("Truncated JPEG arithmetic entropy data.");
        }

        var value = _remaining[0];
        if (value != byte.MaxValue)
        {
            _remaining = _remaining[1..];
            return value;
        }

        if (_remaining.Length < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated marker in JPEG arithmetic entropy data.");
        }

        // D.2.6: Trailing zero bytes are omitted by the encoder. Leave the marker unread.
        if (_remaining[1] != 0)
        {
            return 0;
        }

        _remaining = _remaining[sizeof(ushort)..];
        return value;
    }
}
