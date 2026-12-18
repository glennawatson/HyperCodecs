// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Reads an ICC XYZType tag containing one tristimulus value.</summary>
internal static class IccXyzTag
{
    /// <summary>The length of the type header and the three fixed-point components.</summary>
    private const int Length = 20;

    /// <summary>Reads one XYZ value using the signed ICC fixed-point encoding.</summary>
    /// <param name="tag">The type header and one tristimulus value.</param>
    /// <returns>The decoded XYZ value.</returns>
    /// <exception cref="InvalidDataException">The tag does not contain exactly one valid XYZ element.</exception>
    internal static IccXyz Read(ReadOnlySpan<byte> tag)
    {
        if (tag.Length != Length || !tag.StartsWith("XYZ \0\0\0\0"u8))
        {
            throw new InvalidDataException("The ICC tag must contain a single XYZ value.");
        }

        const int First = sizeof(ulong);
        const int Second = First + sizeof(int);
        const int Third = Second + sizeof(int);
        return new(IccCurveReader.ReadFixedPoint(tag[First..]), IccCurveReader.ReadFixedPoint(tag[Second..]), IccCurveReader.ReadFixedPoint(tag[Third..]));
    }
}
