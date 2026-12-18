// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Flv;

/// <summary>The properties this library uses from an FLV onMetaData script tag, Adobe's Video File Format Specification version 10.1, section E.5.</summary>
/// <param name="Duration">The total duration in seconds, or 0 when absent.</param>
/// <param name="Width">The picture width in pixels, or 0 when absent.</param>
/// <param name="Height">The picture height in pixels, or 0 when absent.</param>
internal readonly record struct FlvMetadata(double Duration, int Width, int Height)
{
    /// <summary>The longest time a tag can carry: 32 bits of milliseconds.</summary>
    private const double LongestSeconds = uint.MaxValue / 1_000D;

    /// <summary>Gets the metadata of a file whose script tags give none.</summary>
    internal static FlvMetadata Empty { get; } = new(0, 0, 0);

    /// <summary>Reads the onMetaData properties from a script tag's data.</summary>
    /// <param name="data">The SCRIPTDATA body: a method name, then its value.</param>
    /// <returns>The properties found before the end of the object or before any damaged value; null when the tag is not onMetaData.</returns>
    internal static FlvMetadata? Read(ReadOnlySpan<byte> data)
    {
        var reader = new FlvScriptReader(data);
        return reader.ReadsMetadataName() ? reader.ReadMetadata() : null;
    }

    /// <summary>Converts a script number to a picture dimension.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The whole dimension, or 0 when it is not a positive whole number that fits.</returns>
    internal static int ToDimension(double value) => value is >= 1 and <= int.MaxValue && double.IsInteger(value) ? (int)value : 0;

    /// <summary>Converts a script number to a duration.</summary>
    /// <param name="value">The number of seconds.</param>
    /// <returns>The duration, or 0 when it is not positive or is longer than any tag time can reach.</returns>
    internal static double ToDuration(double value) => value is > 0 and <= LongestSeconds ? value : 0;
}
