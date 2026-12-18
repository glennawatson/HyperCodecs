// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Audio;

/// <summary>Reads and writes mono IMA ADPCM audio in the DVI4 RTP payload format of RFC 3551 section 4.5.1.</summary>
public static class Dvi4Audio
{
    /// <summary>The bytes in the predictor, step index and reserved field.</summary>
    private const int HeaderBytes = 4;

    /// <summary>The samples represented by the high and low halves of one payload byte.</summary>
    private const int SamplesPerByte = 2;

    /// <summary>The high nibble's shift in a DVI4 payload byte.</summary>
    private const int CodeBits = 4;

    /// <summary>The bits of a compressed sample in its payload byte.</summary>
    private const int CodeMask = 0x0F;

    /// <summary>The polarity bit of a compressed sample.</summary>
    private const int NegativeCode = 0x08;

    /// <summary>The magnitude bit representing a full step.</summary>
    private const int FullStepBit = 0x04;

    /// <summary>The magnitude bit representing half a step.</summary>
    private const int HalfStepBit = 0x02;

    /// <summary>The magnitude bit representing a quarter step.</summary>
    private const int QuarterStepBit = 0x01;

    /// <summary>The shift for a quarter step.</summary>
    private const int QuarterStepShift = 2;

    /// <summary>The shift for the decoder's half-interval offset.</summary>
    private const int HalfIntervalShift = 3;

    /// <summary>The largest decoded step index.</summary>
    private const int LastStepIndex = 88;

    /// <summary>The maximum payload bytes processed between cancellation checks.</summary>
    private const int BlockBytes = 16_384;

    /// <summary>Gets the quantizer steps from IMA Recommended Practices Appendix D section 6.1.</summary>
    private static ReadOnlySpan<short> Steps =>
    [
        0x0007, 0x0008, 0x0009, 0x000A, 0x000B, 0x000C, 0x000D, 0x000E,
        0x0010, 0x0011, 0x0013, 0x0015, 0x0017, 0x0019, 0x001C, 0x001F,
        0x0022, 0x0025, 0x0029, 0x002D, 0x0032, 0x0037, 0x003C, 0x0042,
        0x0049, 0x0050, 0x0058, 0x0061, 0x006B, 0x0076, 0x0082, 0x008F,
        0x009D, 0x00AD, 0x00BE, 0x00D1, 0x00E6, 0x00FD, 0x0117, 0x0133,
        0x0151, 0x0173, 0x0198, 0x01C1, 0x01EE, 0x0220, 0x0256, 0x0292,
        0x02D4, 0x031C, 0x036C, 0x03C3, 0x0424, 0x048E, 0x0502, 0x0583,
        0x0610, 0x06AB, 0x0756, 0x0812, 0x08E0, 0x09C3, 0x0ABD, 0x0BD0,
        0x0CFF, 0x0E4C, 0x0FBA, 0x114C, 0x1307, 0x14EE, 0x1706, 0x1954,
        0x1BDC, 0x1EA5, 0x21B6, 0x2515, 0x28CA, 0x2CDF, 0x315B, 0x364B,
        0x3BB9, 0x41B2, 0x4844, 0x4F7E, 0x5771, 0x602F, 0x69CE, 0x7462, 0x7FFF,
    ];

    /// <summary>Gets the step-index increments selected by the magnitude bits.</summary>
    private static ReadOnlySpan<sbyte> IndexChanges => [-1, -1, -1, -1, 0x02, 0x04, 0x06, 0x08];

    /// <summary>Calculates the byte count needed for one complete DVI4 payload.</summary>
    /// <param name="sampleCount">The positive, even number of mono PCM samples.</param>
    /// <returns>The payload size including the predictor header, excluding the RTP header.</returns>
    public static int GetPayloadSize(int sampleCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleCount);
        ArgumentOutOfRangeException.ThrowIfNotEqual(sampleCount & 1, 0, nameof(sampleCount));
        return HeaderBytes + (sampleCount / SamplesPerByte);
    }

    /// <summary>Calculates the number of samples carried by a DVI4 payload.</summary>
    /// <param name="payloadLength">The packet's payload size, excluding the RTP header.</param>
    /// <returns>The decoded sample count; the predictor in the header is not a sample.</returns>
    public static int GetSampleCount(int payloadLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(payloadLength, HeaderBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(payloadLength, (int.MaxValue / SamplesPerByte) + HeaderBytes);
        return (payloadLength - HeaderBytes) * SamplesPerByte;
    }

    /// <summary>Encodes one DVI4 payload including the network-order predictor and step index.</summary>
    /// <param name="samples">An even number of mono signed 16-bit PCM samples.</param>
    /// <param name="destination">The output buffer, which must not overlap the PCM.</param>
    /// <param name="initial">The terminal state from the preceding packet or the default for a new stream.</param>
    /// <param name="cancellationToken">Cancels between sample blocks.</param>
    /// <returns>The reconstructed predictor and step index to use for the next packet.</returns>
    public static Dvi4State Encode(ReadOnlySpan<short> samples, Span<byte> destination, Dvi4State initial, CancellationToken cancellationToken)
    {
        var size = GetPayloadSize(samples.Length);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, size, nameof(destination));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)initial.StepIndex, LastStepIndex, nameof(initial));
        var payload = destination[..size];
        ArgumentOutOfRangeException.ThrowIfEqual(LinearPcmBuffer.Overlaps(samples, payload), true, nameof(destination));
        cancellationToken.ThrowIfCancellationRequested();
        BinaryPrimitives.WriteInt16BigEndian(payload, initial.Predictor);
        payload[sizeof(short)] = initial.StepIndex;
        payload[HeaderBytes - 1] = 0;

        var state = initial;
        var body = payload[HeaderBytes..];
        for (var offset = 0; offset < body.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(BlockBytes, body.Length - offset);
            state = EncodeBlock(samples.Slice(offset * SamplesPerByte, count * SamplesPerByte), body.Slice(offset, count), state);
            offset += count;
        }

        return state;
    }

    /// <summary>Reconstructs the mono linear PCM samples in a DVI4 payload.</summary>
    /// <param name="payload">The complete DVI4 payload, without an RTP header.</param>
    /// <param name="destination">The PCM output, which must not overlap the payload.</param>
    /// <param name="cancellationToken">Cancels between sample blocks.</param>
    /// <returns>The reconstructed predictor and step index after the last sample.</returns>
    /// <exception cref="InvalidDataException">The payload is truncated or its initial step index is invalid.</exception>
    public static Dvi4State Decode(ReadOnlySpan<byte> payload, Span<short> destination, CancellationToken cancellationToken)
    {
        var state = ReadState(payload);
        var count = (payload.Length - HeaderBytes) * SamplesPerByte;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, count, nameof(destination));
        var samples = destination[..count];
        ArgumentOutOfRangeException.ThrowIfEqual(LinearPcmBuffer.Overlaps(samples, payload), true, nameof(destination));
        cancellationToken.ThrowIfCancellationRequested();

        var body = payload[HeaderBytes..];
        for (var offset = 0; offset < body.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = Math.Min(BlockBytes, body.Length - offset);
            state = DecodeBlock(body.Slice(offset, bytes), samples.Slice(offset * SamplesPerByte, bytes * SamplesPerByte), state);
            offset += bytes;
        }

        return state;
    }

    /// <summary>Reads the initial state, ignoring the reserved byte as required by RFC 3551.</summary>
    /// <param name="payload">The complete wire payload.</param>
    /// <returns>The predictor and step index in the header.</returns>
    /// <exception cref="InvalidDataException">The payload cannot be decoded as a DVI4 block.</exception>
    private static Dvi4State ReadState(ReadOnlySpan<byte> payload)
    {
        if (payload.Length <= HeaderBytes || payload[sizeof(short)] > LastStepIndex || payload.Length > (int.MaxValue / SamplesPerByte) + HeaderBytes)
        {
            throw new InvalidDataException("Invalid DVI4 payload size or step index.");
        }

        return new(BinaryPrimitives.ReadInt16BigEndian(payload), payload[sizeof(short)]);
    }

    /// <summary>Packs successive compressed samples high nibble first as required by RFC 3551.</summary>
    /// <param name="samples">The complete PCM sample pairs in this block.</param>
    /// <param name="body">The exact space for the encoded pairs.</param>
    /// <param name="state">The state at the start of the block.</param>
    /// <returns>The state after the last pair.</returns>
    private static Dvi4State EncodeBlock(ReadOnlySpan<short> samples, Span<byte> body, Dvi4State state)
    {
        for (var index = 0; index < body.Length; index++)
        {
            var sampleOffset = index * SamplesPerByte;
            var first = EncodeSample(samples[sampleOffset], ref state);
            var second = EncodeSample(samples[sampleOffset + 1], ref state);
            body[index] = (byte)((first << CodeBits) | second);
        }

        return state;
    }

    /// <summary>Decodes compressed sample pairs into the caller's PCM span.</summary>
    /// <param name="body">The bounded compressed bytes.</param>
    /// <param name="samples">The destination for two samples per byte.</param>
    /// <param name="state">The state at the start of the block.</param>
    /// <returns>The state after the last pair.</returns>
    private static Dvi4State DecodeBlock(ReadOnlySpan<byte> body, Span<short> samples, Dvi4State state)
    {
        for (var index = 0; index < body.Length; index++)
        {
            var sampleOffset = index * SamplesPerByte;
            var codes = body[index];
            state = ApplyCode(codes >> CodeBits, Steps[state.StepIndex], state);
            samples[sampleOffset] = state.Predictor;
            state = ApplyCode(codes & CodeMask, Steps[state.StepIndex], state);
            samples[sampleOffset + 1] = state.Predictor;
        }

        return state;
    }

    /// <summary>Finds the IMA quantizer code for the signed residual and advances the shared state.</summary>
    /// <param name="sample">The next input sample.</param>
    /// <param name="state">The predictor and step index before and after coding the sample.</param>
    /// <returns>The four-bit signed residual code.</returns>
    private static int EncodeSample(short sample, ref Dvi4State state)
    {
        var step = Steps[state.StepIndex];
        var delta = sample - state.Predictor;
        var magnitude = Math.Abs(delta);
        var full = magnitude >= step;
        magnitude -= full ? step : 0;
        var halfStep = step >> 1;
        var half = magnitude >= halfStep;
        magnitude -= half ? halfStep : 0;
        var code = (delta < 0 ? NegativeCode : 0) | (full ? FullStepBit : 0) | (half ? HalfStepBit : 0)
            | (magnitude >= (step >> QuarterStepShift) ? QuarterStepBit : 0);
        state = ApplyCode(code, step, state);
        return code;
    }

    /// <summary>Applies the IMA reconstruction interval and step update to one sign-magnitude code.</summary>
    /// <param name="code">The four-bit residual.</param>
    /// <param name="step">The current quantizer step.</param>
    /// <param name="state">The predictor and index before the residual.</param>
    /// <returns>The updated signed predictor and step index.</returns>
    private static Dvi4State ApplyCode(int code, int step, Dvi4State state)
    {
        var magnitude = step >> HalfIntervalShift;
        magnitude += (code & FullStepBit) != 0 ? step : 0;
        magnitude += (code & HalfStepBit) != 0 ? step >> 1 : 0;
        magnitude += (code & QuarterStepBit) != 0 ? step >> QuarterStepShift : 0;
        var predicted = state.Predictor + ((code & NegativeCode) != 0 ? -magnitude : magnitude);
        var index = Math.Clamp(state.StepIndex + IndexChanges[code & (NegativeCode - 1)], 0, LastStepIndex);
        return new((short)Math.Clamp(predicted, short.MinValue, short.MaxValue), (byte)index);
    }
}
