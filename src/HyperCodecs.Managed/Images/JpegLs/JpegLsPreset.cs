// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegLs;

/// <summary>The preset coding values carried by an LSE type 1 marker.</summary>
/// <param name="MaximumValue">The highest sample value, or zero for the default.</param>
/// <param name="First">The first positive gradient threshold.</param>
/// <param name="Second">The second positive gradient threshold.</param>
/// <param name="Third">The third positive gradient threshold.</param>
/// <param name="Reset">The context count at which statistics are halved.</param>
internal readonly record struct JpegLsPreset(int MaximumValue, int First, int Second, int Third, int Reset)
{
    /// <summary>The LSE marker selector for preset coding values.</summary>
    internal const byte CodingParameters = 1;

    /// <summary>The number of sixteen-bit fields in an LSE type 1 segment.</summary>
    private const int FieldCount = 5;

    /// <summary>The conventional JPEG-LS context reset.</summary>
    private const int DefaultReset = 64;

    /// <summary>The gradient threshold for eight-bit lossless input.</summary>
    private const int DefaultFirst = 3;

    /// <summary>The second gradient threshold for eight-bit lossless input.</summary>
    private const int DefaultSecond = 7;

    /// <summary>The third gradient threshold for eight-bit lossless input.</summary>
    private const int DefaultThird = 21;

    /// <summary>The first threshold's large-range base.</summary>
    private const int FirstBase = 2;

    /// <summary>The second threshold's large-range base.</summary>
    private const int SecondBase = 3;

    /// <summary>The third threshold's large-range base.</summary>
    private const int ThirdBase = 4;

    /// <summary>The first threshold's near-lossless multiplier.</summary>
    private const int FirstNearFactor = 3;

    /// <summary>The second threshold's near-lossless multiplier.</summary>
    private const int SecondNearFactor = 5;

    /// <summary>The third threshold's near-lossless multiplier.</summary>
    private const int ThirdNearFactor = 7;

    /// <summary>The rounding and branch threshold in the default factor formula.</summary>
    private const int HalfByteRange = 128;

    /// <summary>The normalizing range for default gradient thresholds.</summary>
    private const int ByteRange = 256;

    /// <summary>The upper bound of MAXVAL in the default factor formula.</summary>
    private const int MaximumFactorSample = 4095;

    /// <summary>The minimum and smallest maximum reset threshold.</summary>
    private const int MinimumReset = 3;

    /// <summary>The smallest upper bound for RESET.</summary>
    private const int MinimumMaximumReset = 255;

    /// <summary>Reads an LSE preset payload.</summary>
    /// <param name="payload">The type byte and the five coding parameters.</param>
    /// <returns>The unvalidated parameters.</returns>
    /// <exception cref="InvalidDataException">The preset segment is not the expected length.</exception>
    internal static JpegLsPreset Read(ReadOnlySpan<byte> payload)
    {
        if (payload.Length != 1 + (FieldCount * sizeof(ushort)))
        {
            throw new InvalidDataException("The JPEG-LS preset coding segment has an invalid length.");
        }

        var values = payload[1..];
        return new(
            ReadValue(ref values),
            ReadValue(ref values),
            ReadValue(ref values),
            ReadValue(ref values),
            BinaryPrimitives.ReadUInt16BigEndian(values));
    }

    /// <summary>Resolves zero values and validates their order and range.</summary>
    /// <param name="maximumValue">The effective sample maximum.</param>
    /// <param name="near">The maximum reconstruction error.</param>
    /// <returns>The validated preset.</returns>
    internal JpegLsPreset Resolve(int maximumValue, int near)
    {
        var defaults = GetDefaults(maximumValue, near);
        var preset = new JpegLsPreset(
            maximumValue,
            First == 0 ? defaults.First : First,
            Second == 0 ? defaults.Second : Second,
            Third == 0 ? defaults.Third : Third,
            Reset == 0 ? defaults.Reset : Reset);
        preset.Validate(near);
        return preset;
    }

    /// <summary>Computes the default preset for the sample range and error bound.</summary>
    /// <param name="maximumValue">The sample maximum.</param>
    /// <param name="near">The reconstruction error bound.</param>
    /// <returns>The initial thresholds from T.87 A.3.</returns>
    private static JpegLsPreset GetDefaults(int maximumValue, int near)
    {
        if (maximumValue >= HalfByteRange)
        {
            var factor = (Math.Min(maximumValue, MaximumFactorSample) + HalfByteRange) / ByteRange;
            return ClipThresholds(
                maximumValue,
                near,
                (factor * (DefaultFirst - FirstBase)) + FirstBase + (FirstNearFactor * near),
                (factor * (DefaultSecond - SecondBase)) + SecondBase + (SecondNearFactor * near),
                (factor * (DefaultThird - ThirdBase)) + ThirdBase + (ThirdNearFactor * near));
        }

        var inverseFactor = ByteRange / (maximumValue + 1);
        return ClipThresholds(
            maximumValue,
            near,
            Math.Max(FirstBase, (DefaultFirst / inverseFactor) + (FirstNearFactor * near)),
            Math.Max(SecondBase, (DefaultSecond / inverseFactor) + (SecondNearFactor * near)),
            Math.Max(ThirdBase, (DefaultThird / inverseFactor) + (ThirdNearFactor * near)));
    }

    /// <summary>Applies the standard's ordered lower-bound substitution.</summary>
    /// <param name="maximumValue">The sample maximum.</param>
    /// <param name="near">The reconstruction error bound.</param>
    /// <param name="first">The initial first threshold.</param>
    /// <param name="second">The initial second threshold.</param>
    /// <param name="third">The initial third threshold.</param>
    /// <returns>The default preset.</returns>
    private static JpegLsPreset ClipThresholds(int maximumValue, int near, int first, int second, int third)
    {
        first = ClipThreshold(first, maximumValue, near + 1);
        second = ClipThreshold(second, maximumValue, first);
        third = ClipThreshold(third, maximumValue, second);
        return new(maximumValue, first, second, third, DefaultReset);
    }

    /// <summary>Substitutes the lower bound for a threshold outside the range.</summary>
    /// <param name="value">The candidate threshold.</param>
    /// <param name="maximumValue">The upper bound.</param>
    /// <param name="minimum">The lower bound.</param>
    /// <returns>The effective threshold.</returns>
    private static int ClipThreshold(int value, int maximumValue, int minimum) =>
        value >= minimum && value <= maximumValue ? value : minimum;

    /// <summary>Consumes one big-endian preset field.</summary>
    /// <param name="source">The preset values.</param>
    /// <returns>The unsigned field value.</returns>
    private static ushort ReadValue(ref ReadOnlySpan<byte> source)
    {
        var value = BinaryPrimitives.ReadUInt16BigEndian(source);
        source = source[sizeof(ushort)..];
        return value;
    }

    /// <summary>Checks the resolved gradient and reset thresholds.</summary>
    /// <param name="near">The maximum reconstruction error.</param>
    /// <exception cref="InvalidDataException">The thresholds are unordered or out of range.</exception>
    private void Validate(int near)
    {
        if (First < near + 1 || Second < First || Third < Second || Third > MaximumValue
            || Reset < MinimumReset || Reset > Math.Max(MinimumMaximumReset, MaximumValue))
        {
            throw new InvalidDataException("JPEG-LS gradient or reset thresholds are out of range.");
        }
    }
}
