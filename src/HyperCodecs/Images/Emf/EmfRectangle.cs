// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Emf;

/// <summary>Four signed coordinates from a RectL wire structure.</summary>
/// <param name="Left">The left coordinate.</param>
/// <param name="Top">The top coordinate.</param>
/// <param name="Right">The right coordinate.</param>
/// <param name="Bottom">The bottom coordinate.</param>
internal readonly record struct EmfRectangle(int Left, int Top, int Right, int Bottom)
{
    /// <summary>The number of bytes in a RectL structure.</summary>
    internal const int ByteCount = 16;

    /// <summary>Reads the four coordinates from the start of the input.</summary>
    /// <param name="source">At least one RectL structure.</param>
    /// <returns>The rectangle as recorded.</returns>
    internal static EmfRectangle Read(ReadOnlySpan<byte> source)
    {
        const int RightOffset = 8;
        const int BottomOffset = 12;
        return new(EmfRecord.Int32(source, 0), EmfRecord.Int32(source, sizeof(int)), EmfRecord.Int32(source, RightOffset), EmfRecord.Int32(source, BottomOffset));
    }
}
