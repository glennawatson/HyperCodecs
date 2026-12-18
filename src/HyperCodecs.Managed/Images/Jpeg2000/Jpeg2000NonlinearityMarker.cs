// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads and applies a JPEG 2000 Part 2 point transform (T.801 A.3.10 and Annex K).</summary>
internal readonly ref struct Jpeg2000NonlinearityMarker
{
    /// <summary>The NLT marker code.</summary>
    internal const ushort Code = 0xFF76;

    /// <summary>The Part 2 and nonlinear transform flags in SIZ.</summary>
    internal const ushort Capability = 0x8200;

    /// <summary>The component selector for a scope-wide default.</summary>
    internal const ushort AllComponents = ushort.MaxValue;

    /// <summary>The marker payload bytes before the transform parameters.</summary>
    private const int PrefixBytes = sizeof(ushort) + sizeof(byte) + sizeof(byte);

    /// <summary>The transform selector for a gamma curve.</summary>
    private const byte Gamma = 1;

    /// <summary>The transform selector for a piecewise linear curve.</summary>
    private const byte Table = 2;

    /// <summary>The transform selector for binary complement to sign-magnitude.</summary>
    private const byte SignMagnitude = 3;

    /// <summary>The width of the LUT count, domain endpoints and entry precision.</summary>
    private const int TablePrefixBytes = sizeof(ushort) + (sizeof(uint) * 2) + sizeof(byte);

    /// <summary>The validated marker parameters, borrowed from the codestream.</summary>
    private readonly ReadOnlySpan<byte> _parameters;

    /// <summary>The marker's output sample descriptor.</summary>
    private readonly Jpeg2000SamplePrecision _output;

    /// <summary>The transformation selector (Table A.44).</summary>
    private readonly byte _kind;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000NonlinearityMarker"/> struct.</summary>
    /// <param name="parameters">The transform-specific payload.</param>
    /// <param name="output">The precision after applying the transform.</param>
    /// <param name="kind">The transform selector.</param>
    private Jpeg2000NonlinearityMarker(ReadOnlySpan<byte> parameters, Jpeg2000SamplePrecision output, byte kind)
    {
        _parameters = parameters;
        _output = output;
        _kind = kind;
    }

    /// <summary>Gets whether the resolved marker enables a transform.</summary>
    internal bool IsActive => _kind != 0;

    /// <summary>Gets the component selector from a marker with a complete prefix.</summary>
    /// <param name="payload">The bounded NLT marker data.</param>
    /// <returns>A component number, or <see cref="AllComponents"/>.</returns>
    /// <exception cref="InvalidDataException">The marker prefix is incomplete.</exception>
    internal static ushort GetComponent(ReadOnlySpan<byte> payload) => payload.Length >= PrefixBytes
        ? BinaryPrimitives.ReadUInt16BigEndian(payload)
        : throw new InvalidDataException("Truncated JPEG 2000 nonlinear transform marker.");

    /// <summary>Validates the marker shape before it can be used by any component.</summary>
    /// <param name="payload">The complete payload, without the length word.</param>
    /// <param name="token">Cancels validation of a long lookup table.</param>
    /// <returns>The borrowed transform.</returns>
    /// <exception cref="InvalidDataException">The transform is malformed or uses a reserved value.</exception>
    internal static Jpeg2000NonlinearityMarker Read(ReadOnlySpan<byte> payload, CancellationToken token)
    {
        _ = GetComponent(payload);
        var kind = payload[PrefixBytes - 1];
        var parameters = payload[PrefixBytes..];
        var precision = Jpeg2000SamplePrecision.Read(payload[sizeof(ushort)]);
        if (precision.Bits > Jpeg2000SamplePrecision.MaximumDeclaredBits)
        {
            throw new InvalidDataException("The JPEG 2000 nonlinear output precision is invalid.");
        }

        switch (kind)
        {
            case Gamma:
                {
                    ValidateGamma(parameters);
                    break;
                }

            case Table:
                {
                    ValidateTable(parameters, token);
                    break;
                }

            case 0 or SignMagnitude when parameters.IsEmpty:
                {
                    break;
                }

            default:
                {
                    throw new InvalidDataException("Invalid JPEG 2000 nonlinear transform type or length.");
                }
        }

        return new(parameters, precision, kind);
    }

    /// <summary>Borrows a marker already validated while indexing its scope.</summary>
    /// <param name="payload">The validated marker payload.</param>
    /// <returns>The previously checked transform.</returns>
    internal static Jpeg2000NonlinearityMarker Borrow(ReadOnlySpan<byte> payload) =>
        new(payload[PrefixBytes..], Jpeg2000SamplePrecision.Read(payload[sizeof(ushort)]), payload[PrefixBytes - 1]);

    /// <summary>Returns the maximum unsigned code for the given precision.</summary>
    /// <param name="bits">The sample precision in bits.</param>
    /// <returns>The largest unsigned code.</returns>
    internal static long MaximumCode(int bits) => (1L << bits) - 1;

    /// <summary>Returns the unsigned offset for a sample in its declared range.</summary>
    /// <param name="precision">The sample depth and signedness.</param>
    /// <returns>The signed midpoint, or zero for unsigned samples.</returns>
    internal static long Bias(Jpeg2000SamplePrecision precision) => precision.Signed ? 1L << (precision.Bits - 1) : 0;

    /// <summary>Rounds a transformed level after limiting it to the output range.</summary>
    /// <param name="value">The reconstructed level.</param>
    /// <param name="bias">The magnitude of the smallest signed sample, or zero.</param>
    /// <param name="maximumCode">The largest unsigned code.</param>
    /// <returns>The nearest representable native sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long RoundSample(double value, long bias, long maximumCode) => (long)Math.Round(Math.Clamp(value, -bias, maximumCode - bias));

    /// <summary>Validates a resolved transform against its coded component range.</summary>
    /// <param name="input">The precision before the nonlinear transform.</param>
    /// <returns>The precision after the transform, or the original range when disabled.</returns>
    /// <exception cref="InvalidDataException">The transform is incompatible with the coded precision.</exception>
    internal Jpeg2000SamplePrecision GetOutputPrecision(Jpeg2000SamplePrecision input)
    {
        if ((_kind == SignMagnitude && _output != input) || (_kind == Table && TableIntervals(_parameters) >= (1L << input.Bits)))
        {
            throw new InvalidDataException("The JPEG 2000 nonlinear transform does not match its coded component precision.");
        }

        return _kind == 0 ? input : _output;
    }

    /// <summary>Converts a row or plane of level-shifted samples in place.</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="samples">The reconstructed samples in the SIZ range.</param>
    /// <param name="input">The coded component precision.</param>
    /// <param name="token">Cancels the sample conversion.</param>
    internal void Apply<TSample>(Span<TSample> samples, Jpeg2000SamplePrecision input, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        const int MinimumSamplesPerCode = 2;
        var codes = 1L << input.Bits;
        if (_kind is Gamma or Table && input.Bits <= Jpeg2000SamplePrecision.ByteBits && samples.Length >= codes * MinimumSamplesPerCode)
        {
            ApplyByteMap(this, samples, input, (int)codes, token);
            return;
        }

        ApplyDirect(this, samples, input, token);
    }

    /// <summary>Converts staged source samples to the level-shifted SIZ range before the component and wavelet transforms.</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="samples">The source tile samples with the caller's level shift applied.</param>
    /// <param name="source">The full source plane precision before encoding.</param>
    /// <param name="coded">The coded component precision.</param>
    /// <param name="token">Cancels point conversion.</param>
    internal void ApplyForward<TSample>(Span<TSample> samples, Jpeg2000SamplePrecision source, Jpeg2000SamplePrecision coded, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        if (_kind == 0 && source == coded)
        {
            return;
        }

        var rendered = _kind == 0 ? coded : _output;
        var bias = Bias(rendered);
        var maximum = MaximumCode(rendered.Bits);
        var range = new Jpeg2000ForwardPointRange(UnsignedShift(source), UnsignedShift(coded), -bias, maximum - bias);
        if (_kind is Gamma or Table && rendered.Bits <= Jpeg2000SamplePrecision.ByteBits && samples.Length > maximum)
        {
            ApplyForwardByteMap(this, samples, coded, range, UnsignedShift(rendered), token);
            return;
        }

        ApplyForwardDirect(this, samples, coded, range, token);
    }

    /// <summary>Builds one forward conversion per source code instead of repeating the curve for every pixel.</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="marker">The selected transform.</param>
    /// <param name="samples">The source tile's level-shifted samples.</param>
    /// <param name="coded">The coded component precision.</param>
    /// <param name="range">The source bounds and level shifts.</param>
    /// <param name="renderedShift">The shift of a plane in the tile's own rendered precision.</param>
    /// <param name="token">Cancels generating or applying the map.</param>
    private static void ApplyForwardByteMap<TSample>(
        Jpeg2000NonlinearityMarker marker,
        Span<TSample> samples,
        Jpeg2000SamplePrecision coded,
        in Jpeg2000ForwardPointRange range,
        long renderedShift,
        CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        Span<TSample> scratch = stackalloc TSample[byte.MaxValue + 1];
        var map = scratch[..(int)(range.Maximum - range.Minimum + 1)];
        if (marker._kind == Table && coded.Bits <= Jpeg2000SamplePrecision.ByteBits)
        {
            marker.ReadLookup(coded).InvertBytes(map, token);
        }
        else
        {
            for (var code = 0; code < map.Length; code++)
            {
                map[code] = TSample.CreateChecked(code + range.Minimum - renderedShift);
            }

            ApplyForwardDirect(marker, map, coded, range with { SourceShift = renderedShift }, token);
        }

        for (var index = 0; index < samples.Length; index++)
        {
            Jpeg2000RowWriter.CheckCancellation(index, token);
            samples[index] = map[(int)(range.Read(samples[index]) - range.Minimum)];
        }
    }

    /// <summary>Applies the appropriate forward point transform in the tile workspace.</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="marker">The selected transform.</param>
    /// <param name="samples">The staged tile samples.</param>
    /// <param name="coded">The coded component precision.</param>
    /// <param name="range">The source bounds and level shifts.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplyForwardDirect<TSample>(
        Jpeg2000NonlinearityMarker marker,
        Span<TSample> samples,
        Jpeg2000SamplePrecision coded,
        in Jpeg2000ForwardPointRange range,
        CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        switch (marker._kind)
        {
            case Gamma:
                {
                    ForwardGamma(marker, samples, coded, range, token);
                    break;
                }

            case Table:
                {
                    ForwardTable(marker, samples, coded, range, token);
                    break;
                }

            default:
                {
                    ForwardInteger(samples, range, marker._kind == SignMagnitude && coded.Signed, token);
                    break;
                }
        }
    }

    /// <summary>Applies the normalized forward gamma curve (K-1).</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="marker">The selected transform.</param>
    /// <param name="samples">The staged tile samples.</param>
    /// <param name="coded">The coded component precision.</param>
    /// <param name="range">The source bounds and level shifts.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ForwardGamma<TSample>(Jpeg2000NonlinearityMarker marker, Span<TSample> samples, Jpeg2000SamplePrecision coded, in Jpeg2000ForwardPointRange range, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var (exponent, slope, threshold, coefficient, offset) = Jpeg2000NonlinearGamma.Read(marker._parameters);
        var toe = threshold / slope;
        var sourceMaximum = MaximumCode(marker._output.Bits);
        var codedMaximum = MaximumCode(coded.Bits);
        var codedBias = Bias(coded);
        for (var index = 0; index < samples.Length; index++)
        {
            Jpeg2000RowWriter.CheckCancellation(index, token);
            var value = (double)range.Read(samples[index]) / sourceMaximum;
            var magnitude = Math.Abs(value);
            var curve = magnitude <= toe ? magnitude * slope : (coefficient * Math.Pow(magnitude, exponent)) - offset;
            var mapped = RoundSample((value < 0 ? -curve : curve) * codedMaximum, codedBias, codedMaximum);
            samples[index] = TSample.CreateChecked(mapped - range.CodedShift);
        }
    }

    /// <summary>Maps the source sample to a nearest discrete code of the specified decoder curve.</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="marker">The selected transform.</param>
    /// <param name="samples">The staged tile samples.</param>
    /// <param name="coded">The coded component precision.</param>
    /// <param name="range">The source bounds and level shifts.</param>
    /// <param name="token">Cancels searching the lookup table.</param>
    [SkipLocalsInit]
    private static void ForwardTable<TSample>(Jpeg2000NonlinearityMarker marker, Span<TSample> samples, Jpeg2000SamplePrecision coded, in Jpeg2000ForwardPointRange range, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        const int StackRuns = 8;
        Span<Jpeg2000NonlinearLookupRun> initial = stackalloc Jpeg2000NonlinearLookupRun[StackRuns];
        var buffer = new Jpeg2000LayerBuffer<Jpeg2000NonlinearLookupRun>(initial);
        try
        {
            var lookup = marker.ReadLookup(coded);
            lookup.GetRuns(ref buffer, token);
            var runs = buffer.Items;
            var midpoint = 1L << (coded.Bits - 1);
            for (var index = 0; index < samples.Length; index++)
            {
                Jpeg2000RowWriter.CheckCancellation(index, token);
                samples[index] = TSample.CreateChecked(lookup.Encode(range.Read(samples[index]), runs) - midpoint);
            }
        }
        finally
        {
            buffer.Dispose();
        }
    }

    /// <summary>Converts a signed code representation or applies only the coded level shift.</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="samples">The staged tile samples.</param>
    /// <param name="range">The source bounds and level shifts.</param>
    /// <param name="signMagnitude">Whether negative codes use the sign-magnitude transform.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ForwardInteger<TSample>(Span<TSample> samples, in Jpeg2000ForwardPointRange range, bool signMagnitude, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        for (var index = 0; index < samples.Length; index++)
        {
            Jpeg2000RowWriter.CheckCancellation(index, token);
            var native = range.Read(samples[index]);
            var coded = signMagnitude && native < 0 ? FlipNegativeCode(native, range.Minimum) : native;
            samples[index] = TSample.CreateChecked(coded - range.CodedShift);
        }
    }

    /// <summary>Transforms the finite set of input codes once and looks up the result for each sample.</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="marker">The selected nonlinear marker.</param>
    /// <param name="samples">The level-shifted samples to convert.</param>
    /// <param name="input">The coded component precision.</param>
    /// <param name="codes">The number of distinct byte-sized input codes.</param>
    /// <param name="token">Cancels building or applying the map.</param>
    private static void ApplyByteMap<TSample>(Jpeg2000NonlinearityMarker marker, Span<TSample> samples, Jpeg2000SamplePrecision input, int codes, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        Span<TSample> map = stackalloc TSample[byte.MaxValue + 1];
        map = map[..codes];
        var bias = (int)Bias(input);
        for (var code = 0; code < map.Length; code++)
        {
            map[code] = TSample.CreateChecked(code - bias);
        }

        ApplyDirect(marker, map, input, token);
        for (var index = 0; index < samples.Length; index++)
        {
            Jpeg2000RowWriter.CheckCancellation(index, token);
            samples[index] = map[int.CreateChecked(samples[index]) + bias];
        }
    }

    /// <summary>Applies the selected transform directly to each sample.</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="marker">The selected nonlinear transform.</param>
    /// <param name="samples">The level-shifted samples to convert.</param>
    /// <param name="input">The coded precision.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplyDirect<TSample>(Jpeg2000NonlinearityMarker marker, Span<TSample> samples, Jpeg2000SamplePrecision input, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        switch (marker._kind)
        {
            case Gamma:
                {
                    ApplyGamma(marker, samples, input, token);
                    break;
                }

            case Table:
                {
                    ApplyTable(marker, samples, input, token);
                    break;
                }

            case SignMagnitude when input.Signed:
                {
                    ApplySignMagnitude(samples, input, token);
                    break;
                }
        }
    }

    /// <summary>Checks the exact gamma length and the nonzero divisors in (K-2).</summary>
    /// <param name="parameters">The curve parameter bytes.</param>
    /// <exception cref="InvalidDataException">The parameters cannot define the inverse curve.</exception>
    private static void ValidateGamma(ReadOnlySpan<byte> parameters)
    {
        if (parameters.Length != Jpeg2000NonlinearGamma.Length)
        {
            throw new InvalidDataException("Invalid JPEG 2000 nonlinear gamma parameters.");
        }

        var gamma = Jpeg2000NonlinearGamma.Read(parameters);
        if (gamma is { Exponent: 0 } or { Slope: 0 } or { Coefficient: 0 })
        {
            throw new InvalidDataException("JPEG 2000 nonlinear gamma exponent, slope and coefficient must be positive.");
        }
    }

    /// <summary>Checks the extent, domain and entry range of the piecewise linear table.</summary>
    /// <param name="parameters">The table header and encoded entries.</param>
    /// <param name="token">Cancels checking table values.</param>
    /// <exception cref="InvalidDataException">The table length, domain or values are invalid.</exception>
    private static void ValidateTable(ReadOnlySpan<byte> parameters, CancellationToken token)
    {
        const int MaximumIntervals = 8191;
        const int MaximumTableBits = sizeof(uint) * Jpeg2000SamplePrecision.ByteBits;
        if (parameters.Length < TablePrefixBytes || TableIntervals(parameters) is 0 or > MaximumIntervals || parameters[TablePrefixBytes - 1] is 0 or > MaximumTableBits)
        {
            throw new InvalidDataException("Invalid JPEG 2000 nonlinear lookup table header.");
        }

        var bits = parameters[TablePrefixBytes - 1];
        var entryBytes = Jpeg2000NonlinearLookup.EntryBytes(bits);
        var entries = parameters[TablePrefixBytes..];
        if (entries.Length != (TableIntervals(parameters) + 1) * entryBytes || DomainStart(parameters) >= DomainEnd(parameters))
        {
            throw new InvalidDataException("Invalid JPEG 2000 nonlinear lookup table extent or domain.");
        }

        var maximum = MaximumCode(bits);
        for (var offset = 0; offset < entries.Length; offset += entryBytes)
        {
            Jpeg2000RowWriter.CheckCancellation(offset, token);
            if (Jpeg2000NonlinearLookup.ReadEntry(entries[offset..], entryBytes) > maximum)
            {
                throw new InvalidDataException("A JPEG 2000 nonlinear lookup table value exceeds the declared precision.");
            }
        }
    }

    /// <summary>Applies the normalized inverse gamma curve from (K-2) and (K-3).</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="marker">The selected gamma marker.</param>
    /// <param name="samples">The level-shifted samples.</param>
    /// <param name="input">The coded precision.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplyGamma<TSample>(Jpeg2000NonlinearityMarker marker, Span<TSample> samples, Jpeg2000SamplePrecision input, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var (exponent, slope, threshold, coefficient, offset) = Jpeg2000NonlinearGamma.Read(marker._parameters);
        var inverseExponent = 1D / exponent;
        var inputMaximum = MaximumCode(input.Bits);
        var outputMaximum = MaximumCode(marker._output.Bits);
        var outputBias = Bias(marker._output);
        for (var index = 0; index < samples.Length; index++)
        {
            Jpeg2000RowWriter.CheckCancellation(index, token);
            var value = (double)long.CreateChecked(samples[index]) / inputMaximum;
            var magnitude = Math.Abs(value);
            var output = magnitude <= threshold ? magnitude / slope : Math.Pow((magnitude + offset) / coefficient, inverseExponent);
            samples[index] = TSample.CreateChecked(RoundSample(Math.CopySign(output * outputMaximum, value), outputBias, outputMaximum));
        }
    }

    /// <summary>Applies the clipped piecewise linear transform from (K-6) through (K-9).</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="marker">The selected lookup table marker.</param>
    /// <param name="samples">The level-shifted samples.</param>
    /// <param name="input">The coded precision.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplyTable<TSample>(Jpeg2000NonlinearityMarker marker, Span<TSample> samples, Jpeg2000SamplePrecision input, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var lookup = marker.ReadLookup(input);
        var inputBias = Bias(input);
        for (var index = 0; index < samples.Length; index++)
        {
            Jpeg2000RowWriter.CheckCancellation(index, token);
            var code = long.CreateChecked(samples[index]) + inputBias;
            samples[index] = TSample.CreateChecked(lookup.Decode(code));
        }
    }

    /// <summary>Reverses the order of negative code values without changing positive values (K.2.3).</summary>
    /// <typeparam name="TSample">The integer sample storage.</typeparam>
    /// <param name="samples">The signed reconstructed samples.</param>
    /// <param name="input">The coded signed precision.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplySignMagnitude<TSample>(Span<TSample> samples, Jpeg2000SamplePrecision input, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var minimum = -Bias(input);
        for (var index = 0; index < samples.Length; index++)
        {
            Jpeg2000RowWriter.CheckCancellation(index, token);
            var sample = long.CreateChecked(samples[index]);
            if (sample < 0)
            {
                samples[index] = TSample.CreateChecked(FlipNegativeCode(sample, minimum));
            }
        }
    }

    /// <summary>Reads the number of intervals between lookup table points.</summary>
    /// <param name="parameters">The lookup table parameters.</param>
    /// <returns>One less than the number of table points.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int TableIntervals(ReadOnlySpan<byte> parameters) => BinaryPrimitives.ReadUInt16BigEndian(parameters);

    /// <summary>Reads the first domain coordinate in units of 1 / (2³² − 1).</summary>
    /// <param name="parameters">The lookup table parameters.</param>
    /// <returns>The first domain coordinate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint DomainStart(ReadOnlySpan<byte> parameters) => BinaryPrimitives.ReadUInt32BigEndian(parameters[sizeof(ushort)..]);

    /// <summary>Reads the last domain coordinate in units of 1 / (2³² − 1).</summary>
    /// <param name="parameters">The lookup table parameters.</param>
    /// <returns>The last domain coordinate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint DomainEnd(ReadOnlySpan<byte> parameters) => BinaryPrimitives.ReadUInt32BigEndian(parameters[(sizeof(ushort) + sizeof(uint))..]);

    /// <summary>Reverses the ordering of the negative codes (K.2.3).</summary>
    /// <param name="code">The negative sample value.</param>
    /// <param name="minimum">The smallest sample at this precision.</param>
    /// <returns>The code in the other sign representation.</returns>
    private static long FlipNegativeCode(long code, long minimum) => minimum - code - 1;

    /// <summary>Gets the level shift from T.800 G.1.1.</summary>
    /// <param name="precision">The sample precision and signedness.</param>
    /// <returns>The midpoint for unsigned samples and zero for signed samples.</returns>
    private static long UnsignedShift(Jpeg2000SamplePrecision precision) => precision.Signed ? 0 : 1L << (precision.Bits - 1);

    /// <summary>Borrows the validated lookup table and its normalized ranges.</summary>
    /// <param name="coded">The coded component precision.</param>
    /// <returns>The same transfer curve for reading or writing.</returns>
    private Jpeg2000NonlinearLookup ReadLookup(Jpeg2000SamplePrecision coded) => new(
        _parameters[TablePrefixBytes..],
        TableIntervals(_parameters),
        DomainStart(_parameters),
        DomainEnd(_parameters),
        _parameters[TablePrefixBytes - 1],
        coded,
        _output);
}
