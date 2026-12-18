// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Converts and blends straight-alpha EMF+ colors.</summary>
internal static class EmfPlusColor
{
    /// <summary>The shift of the alpha component in the file and logical output value.</summary>
    internal const int AlphaShift = 24;

    /// <summary>The shift of the green component in the file and logical output value.</summary>
    private const int GreenShift = 8;

    /// <summary>The shift of the red component in the file or blue in the logical output.</summary>
    private const int RedBlueShift = 16;

    /// <summary>Converts a file ARGB value to logical little-endian RGBA.</summary>
    /// <param name="alphaRedGreenBlue">The little-endian file integer.</param>
    /// <returns>The output value before conversion to native byte order.</returns>
    internal static uint ToRedGreenBlueAlpha(uint alphaRedGreenBlue) =>
        (alphaRedGreenBlue & 0xFF00FF00U) | ((alphaRedGreenBlue & byte.MaxValue) << RedBlueShift) | ((alphaRedGreenBlue >> RedBlueShift) & byte.MaxValue);

    /// <summary>Converts between logical little-endian RGBA and native byte order.</summary>
    /// <param name="redGreenBlueAlpha">The pixel in the source byte order.</param>
    /// <returns>The pixel in the other byte order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint ToOtherByteOrder(uint redGreenBlueAlpha) =>
        BinaryPrimitives.ReadUInt32LittleEndian(MemoryMarshal.AsBytes(new ReadOnlySpan<uint>(in redGreenBlueAlpha)));

    /// <summary>Composites a partially transparent pixel over the current destination pixel.</summary>
    /// <param name="source">The logical RGBA source pixel.</param>
    /// <param name="destination">The logical RGBA destination pixel.</param>
    /// <returns>The logical straight-alpha RGBA result.</returns>
    internal static uint Over(uint source, uint destination)
    {
        var alpha = source >> AlphaShift;
        var sourceWeight = alpha * byte.MaxValue;
        var destinationWeight = (destination >> AlphaShift) * (byte.MaxValue - alpha);
        var total = sourceWeight + destinationWeight;
        var red = BlendChannel(source, destination, sourceWeight, destinationWeight);
        var green = BlendChannel(source >> GreenShift, destination >> GreenShift, sourceWeight, destinationWeight);
        var blue = BlendChannel(source >> RedBlueShift, destination >> RedBlueShift, sourceWeight, destinationWeight);
        var outputAlpha = (total + (byte.MaxValue >> 1)) / byte.MaxValue;
        return red | (green << GreenShift) | (blue << RedBlueShift) | (outputAlpha << AlphaShift);
    }

    /// <summary>Blends a component with alpha weights and rounds to the nearest sample.</summary>
    /// <param name="source">The source component in the low byte.</param>
    /// <param name="destination">The destination component in the low byte.</param>
    /// <param name="sourceWeight">The source alpha contribution.</param>
    /// <param name="destinationWeight">The destination alpha contribution.</param>
    /// <returns>The straight-alpha component value.</returns>
    private static uint BlendChannel(uint source, uint destination, uint sourceWeight, uint destinationWeight)
    {
        var total = sourceWeight + destinationWeight;
        var weighted = ((source & byte.MaxValue) * sourceWeight) + ((destination & byte.MaxValue) * destinationWeight);
        return (weighted + (total >> 1)) / total;
    }
}
