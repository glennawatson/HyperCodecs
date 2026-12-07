// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Evaluates either a sampled curve or a power curve without copying sample data.</summary>
internal readonly ref struct IccToneCurve
{
    /// <summary>The sampled unsigned 16-bit data, empty for a power curve.</summary>
    private readonly ReadOnlySpan<byte> _samples;

    /// <summary>The transfer function when there is no sample table.</summary>
    private readonly IccPowerCurve _power;

    /// <summary>Whether the curve passes normalized inputs through without evaluating a function.</summary>
    private readonly bool _identity;

    /// <summary>Initializes a new instance of the <see cref="IccToneCurve"/> struct using power coefficients.</summary>
    /// <param name="power">The power function parameters.</param>
    /// <param name="identity">Whether the curve passes through unchanged.</param>
    internal IccToneCurve(scoped in IccPowerCurve power, bool identity)
    {
        _power = power;
        _identity = identity;
    }

    /// <summary>Initializes a new instance of the <see cref="IccToneCurve"/> struct using uniformly spaced samples.</summary>
    /// <param name="samples">At least two big-endian unsigned 16-bit samples.</param>
    internal IccToneCurve(ReadOnlySpan<byte> samples) => _samples = samples;

    /// <summary>Linearly interpolates the unsigned 16-bit samples of a curveType.</summary>
    /// <param name="samples">The big-endian curve table.</param>
    /// <param name="input">The device sample in the range zero through one.</param>
    /// <returns>The normalized curve response.</returns>
    internal static double EvaluateSamples(ReadOnlySpan<byte> samples, double input)
    {
        var lastSegment = (samples.Length / sizeof(ushort)) - 1;
        var position = input * lastSegment;
        var index = Math.Min((int)position, lastSegment - 1);
        var start = BinaryPrimitives.ReadUInt16BigEndian(samples[(index * sizeof(ushort))..]);
        var end = BinaryPrimitives.ReadUInt16BigEndian(samples[((index + 1) * sizeof(ushort))..]);
        return (start + ((end - start) * (position - index))) / ushort.MaxValue;
    }

    /// <summary>Converts one normalized device sample into its linear response.</summary>
    /// <param name="input">The device sample in the range zero through one.</param>
    /// <returns>The linear response in the range zero through one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal double Evaluate(double input)
    {
        if (_identity)
        {
            return input;
        }

        return _samples.IsEmpty ? _power.Evaluate(input) : EvaluateSamples(_samples, input);
    }
}
