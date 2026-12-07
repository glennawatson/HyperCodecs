// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Reads unsigned interleaved samples in ISO 32000-2 section 8.9.3 wire order.</summary>
internal ref struct IccPackedSamples
{
    /// <summary>The four output colour and opacity bytes per pixel.</summary>
    internal const int PixelBytes = ImageSize.PixelBytes;

    /// <summary>The number of bits in each byte of the source.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits stored in a big-endian word.</summary>
    private const int WordBits = 16;

    /// <summary>The number of bits stored in a nibble.</summary>
    private const int NibbleBits = 4;

    /// <summary>The number of bits stored in a two-bit sample.</summary>
    private const int PairBits = 2;

    /// <summary>The length of one component's decode pair.</summary>
    private const int PairSize = 2;

    /// <summary>The number of word samples in a four-channel device pixel.</summary>
    private const int FourChannels = 4;

    /// <summary>The validated bytes containing the row.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The optional caller-specified endpoints.</summary>
    private readonly ReadOnlySpan<float> _decode;

    /// <summary>The width of one sample.</summary>
    private readonly int _bits;

    /// <summary>The inclusive maximum encoded sample.</summary>
    private readonly int _mask;

    /// <summary>The reciprocal of the encoded sample maximum.</summary>
    private readonly float _unit;

    /// <summary>The double-precision reciprocal used by explicit decode endpoints.</summary>
    private readonly double _preciseUnit;

    /// <summary>The starting endpoints for four-channel word decoding.</summary>
    private readonly Vector256<double> _starts;

    /// <summary>The ending endpoints for four-channel word decoding.</summary>
    private readonly Vector256<double> _ends;

    /// <summary>Whether this row can decode four big-endian word samples in parallel.</summary>
    private readonly bool _wordDecode;

    /// <summary>The byte containing the next sample.</summary>
    private int _offset;

    /// <summary>The shift from the next packed sample to the low bits of the byte.</summary>
    private int _shift;

    /// <summary>Initializes a new instance of the <see cref="IccPackedSamples"/> struct and bounds the complete output.</summary>
    /// <param name="row">The packed row and its metadata.</param>
    /// <param name="channels">The number of device components from the validated ICC profile.</param>
    /// <param name="destination">The caller-owned BGRA output.</param>
    /// <exception cref="ArgumentException">The decode endpoints, opacity, or buffers are invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel count, sample width, or buffer lengths are invalid.</exception>
    internal IccPackedSamples(IccPackedRow row, int channels, Span<byte> destination)
    {
        var pixels = row.PixelCount;
        var bits = row.BitsPerComponent;
        ArgumentOutOfRangeException.ThrowIfNegative(pixels, nameof(row));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixels, destination.Length / PixelBytes, nameof(destination));
        if (bits is not (1 or PairBits or NibbleBits or ByteBits or WordBits))
        {
            throw new ArgumentOutOfRangeException(nameof(row), "ICC packed samples must contain 1, 2, 4, 8, or 16 bits.");
        }

        var length = (((long)pixels * channels * bits) + (ByteBits - 1)) / ByteBits;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, row.Samples.Length, nameof(row));
        ValidateRanges(row.Decode, channels);
        ValidateOpacity(row.Opacity, pixels);

        _bits = bits;
        _mask = (1 << bits) - 1;
        _unit = 1F / _mask;
        _preciseUnit = 1.0 / _mask;
        _source = row.Samples[..(int)length];
        _decode = row.Decode;
        _shift = ByteBits - bits;
        _wordDecode = CanDecodeFourWords(bits, channels, !_decode.IsEmpty);
        if (_wordDecode)
        {
            _starts = LoadEndpoints(_decode);
            _ends = LoadEndpoints(_decode[1..]);
        }

        var output = destination[..(pixels * PixelBytes)];
        if (_source.Overlaps(output) || row.Opacity.Overlaps(output) || MemoryMarshal.AsBytes(row.Decode).Overlaps(output))
        {
            throw new ArgumentException("ICC input spans cannot overlap the output.", nameof(destination));
        }
    }

    /// <summary>Gets the size of the sample's integer domain.</summary>
    internal readonly int CodeCount => _mask + 1;

    /// <summary>Decodes the next device pixel without reducing its sample precision.</summary>
    /// <param name="values">Receives one normalized value per profile component.</param>
    internal void Read(scoped Span<float> values)
    {
        if (_bits == ByteBits && _decode.IsEmpty)
        {
            IccLookupClut.LoadBytes(_source[_offset..], values);
            _offset += values.Length;
            return;
        }

        if (_wordDecode)
        {
            ReadFourWords(values);
            return;
        }

        for (var channel = 0; channel < values.Length; channel++)
        {
            var code = ReadCode();
            values[channel] = Normalize(code, channel);
        }
    }

    /// <summary>Reads one raw sample, skipping to the next byte when a packed byte is consumed.</summary>
    /// <returns>The integer sample in wire order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadCode()
    {
        if (_bits == WordBits)
        {
            var value = BinaryPrimitives.ReadUInt16BigEndian(_source[_offset..]);
            _offset += sizeof(ushort);
            return value;
        }

        var code = (_source[_offset] >> _shift) & _mask;
        _shift -= _bits;
        if (_shift < 0)
        {
            _shift = ByteBits - _bits;
            _offset++;
        }

        return code;
    }

    /// <summary>Returns the component value after optional linear decoding and clipping.</summary>
    /// <param name="code">The integer wire sample.</param>
    /// <param name="channel">The device component index.</param>
    /// <returns>The normalized ICC device value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly float Normalize(int code, int channel) => _decode.IsEmpty ? code * _unit : Decode(code, channel);

    /// <summary>Checks that optional decode endpoints describe every component.</summary>
    /// <param name="endpoints">The normalized code endpoints.</param>
    /// <param name="channels">The number of profile components.</param>
    /// <exception cref="ArgumentException">The endpoints do not describe every component or include non-finite values.</exception>
    private static void ValidateRanges(ReadOnlySpan<float> endpoints, int channels)
    {
        if (endpoints.IsEmpty)
        {
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(endpoints.Length, channels * PairSize);
        foreach (var value in endpoints)
        {
            if (!float.IsFinite(value))
            {
                throw new ArgumentException("ICC decode endpoints must be finite.", nameof(endpoints));
            }
        }
    }

    /// <summary>Bounds an optional opacity row to the specified pixel count.</summary>
    /// <param name="opacity">The separate byte alpha samples.</param>
    /// <param name="pixels">The number of output pixels.</param>
    private static void ValidateOpacity(ReadOnlySpan<byte> opacity, int pixels)
    {
        if (!opacity.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(opacity.Length, pixels);
        }
    }

    /// <summary>Checks that the row matches the four-channel word kernel.</summary>
    /// <param name="bits">The packed sample depth.</param>
    /// <param name="channels">The number of device channels.</param>
    /// <param name="hasEndpoints">Whether the caller supplied endpoint pairs.</param>
    /// <returns>Whether all endpoint lanes can be prepared and decoded together.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CanDecodeFourWords(int bits, int channels, bool hasEndpoints) =>
        Vector256.IsHardwareAccelerated && bits == WordBits && channels == FourChannels && hasEndpoints;

    /// <summary>Gathers one endpoint from all four decode pairs.</summary>
    /// <param name="endpoints">The pairs beginning at the first selected endpoint.</param>
    /// <returns>All four endpoints, in device order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<double> LoadEndpoints(ReadOnlySpan<float> endpoints) =>
        Vector256.Create((double)endpoints[0], endpoints[PairSize], endpoints[FourChannels], endpoints[FourChannels + PairSize]);

    /// <summary>Decodes one big-endian four-channel pixel with all four endpoints in parallel.</summary>
    /// <param name="values">The four normalized outputs.</param>
    private void ReadFourWords(scoped Span<float> values)
    {
        const int TwoWords = WordBits + WordBits;
        const int ThreeWords = TwoWords + WordBits;
        var packed = BinaryPrimitives.ReadUInt64BigEndian(_source[_offset..]);
        _offset += sizeof(ulong);
        var codes = Vector128.Create(
            (int)(packed >> ThreeWords),
            (int)((packed >> TwoWords) & ushort.MaxValue),
            (int)((packed >> WordBits) & ushort.MaxValue),
            (int)(packed & ushort.MaxValue));

        // Conversion to float is exact for 16-bit integers. Double intermediates keep even very wide decode ranges finite.
        var units = Vector256.WidenLower(Vector256.Create(Vector128.ConvertToSingle(codes), Vector128<float>.Zero)) * _preciseUnit;
        var mapped = (_starts * (Vector256<double>.One - units)) + (_ends * units);
        var clipped = Vector256.Clamp(mapped, Vector256<double>.Zero, Vector256<double>.One);
        Vector256.Narrow(clipped, Vector256<double>.Zero).GetLower().CopyTo(values);
    }

    /// <summary>Maps the integer through its decode endpoints, then clips to the ICC unit range.</summary>
    /// <param name="code">The integer wire sample.</param>
    /// <param name="channel">The device component index.</param>
    /// <returns>The normalized ICC device value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly float Decode(int code, int channel)
    {
        var start = (double)_decode[channel * PairSize];
        var end = (double)_decode[(channel * PairSize) + 1];
        var fraction = code * _preciseUnit;
        return (float)Math.Clamp((start * (1 - fraction)) + (end * fraction), 0, 1);
    }
}
