// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Qoi;

/// <summary>Applies QOI channel operations to a pixel with red packed in the low byte.</summary>
internal static class QoiPixel
{
    /// <summary>The opaque black pixel preceding the first chunk.</summary>
    internal const uint Initial = 0xFF000000;

    /// <summary>The shift of the green byte from the red byte.</summary>
    private const int GreenShift = 8;

    /// <summary>The shift of the blue byte from the red byte.</summary>
    private const int BlueShift = GreenShift * 2;

    /// <summary>The shift of the alpha byte from the red byte.</summary>
    private const int AlphaShift = BlueShift + GreenShift;

    /// <summary>The mask that keeps just the alpha byte.</summary>
    private const uint AlphaMask = Initial;

    /// <summary>The shift of the two-bit red difference.</summary>
    private const int DifferenceRedShift = 4;

    /// <summary>The shift of the two-bit green difference.</summary>
    private const int DifferenceGreenShift = 2;

    /// <summary>The mask of a two-bit difference.</summary>
    private const int DifferenceMask = 0b11;

    /// <summary>The bias of each two-bit difference.</summary>
    private const int DifferenceBias = 2;

    /// <summary>The bias of the luma chunk's six-bit green difference.</summary>
    private const int LumaGreenBias = 32;

    /// <summary>The bias of each four-bit relative difference.</summary>
    private const int LumaRelativeBias = 8;

    /// <summary>The shift of the four-bit red relative difference.</summary>
    private const int LumaRedShift = 4;

    /// <summary>The mask of the four-bit blue relative difference.</summary>
    private const int LumaBlueMask = 0b1111;

    /// <summary>The offset of the blue byte in a literal RGB chunk.</summary>
    private const int LiteralBlueOffset = 2;

    /// <summary>The red channel's contribution per unit to the QOI index hash.</summary>
    private const int RedWeight = 3;

    /// <summary>The green channel's contribution per unit to the QOI index hash.</summary>
    private const int GreenWeight = 5;

    /// <summary>The blue channel's contribution per unit to the QOI index hash.</summary>
    private const int BlueWeight = 7;

    /// <summary>The alpha channel's contribution per unit to the QOI index hash.</summary>
    private const int AlphaWeight = 11;

    /// <summary>The byte count of an RGB literal with its tag.</summary>
    private const int RedGreenBlueChunkLength = QoiImage.RedGreenBlueLength + 1;

    /// <summary>Returns the weighted sum used to choose a pixel slot.</summary>
    /// <param name="pixel">The packed RGBA value.</param>
    /// <returns>The hash before reduction to the table length.</returns>
    internal static int Hash(uint pixel) => ((byte)pixel * RedWeight)
        + ((byte)(pixel >> GreenShift) * GreenWeight)
        + ((byte)(pixel >> BlueShift) * BlueWeight)
        + ((int)(pixel >> AlphaShift) * AlphaWeight);

    /// <summary>Checks whether the current pixel needs a new alpha sample.</summary>
    /// <param name="previous">The preceding pixel.</param>
    /// <param name="pixel">The current packed pixel.</param>
    /// <returns>Whether the alpha byte changed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool AlphaChanged(uint previous, uint pixel) => ((previous ^ pixel) & AlphaMask) != 0;

    /// <summary>Writes the shortest RGB change when alpha has not changed.</summary>
    /// <param name="previous">The preceding packed pixel.</param>
    /// <param name="pixel">The current packed pixel.</param>
    /// <param name="destination">Room for an RGB literal including its tag.</param>
    /// <returns>The size of the resulting DIFF, LUMA or RGB chunk.</returns>
    internal static int WriteRedGreenBlueChange(uint previous, uint pixel, Span<byte> destination)
    {
        // Signed byte differences undo the decoder's per-channel wraparound.
        var red = ChannelDelta(previous, pixel, 0);
        var green = ChannelDelta(previous, pixel, GreenShift);
        var blue = ChannelDelta(previous, pixel, BlueShift);
        var difference = (red + DifferenceBias) | (green + DifferenceBias) | (blue + DifferenceBias);
        if ((difference & ~DifferenceMask) == 0)
        {
            destination[0] = (byte)(QoiImage.DifferenceStart | ((red + DifferenceBias) << DifferenceRedShift) | ((green + DifferenceBias) << DifferenceGreenShift) | (blue + DifferenceBias));
            return 1;
        }

        var biasedGreen = green + LumaGreenBias;
        var deltaRed = red - green + LumaRelativeBias;
        var deltaBlue = blue - green + LumaRelativeBias;
        if ((biasedGreen & ~QoiImage.ShortPayload) == 0 && ((deltaRed | deltaBlue) & ~LumaBlueMask) == 0)
        {
            destination[0] = (byte)(QoiImage.LumaStart | biasedGreen);
            destination[1] = (byte)((deltaRed << LumaRedShift) | deltaBlue);
            return sizeof(ushort);
        }

        destination[0] = QoiImage.RedGreenBlueTag;
        destination[1] = unchecked((byte)pixel);
        destination[sizeof(ushort)] = unchecked((byte)(pixel >> GreenShift));
        destination[QoiImage.RedGreenBlueLength] = unchecked((byte)(pixel >> BlueShift));
        return RedGreenBlueChunkLength;
    }

    /// <summary>Replaces colour channels without changing alpha.</summary>
    /// <param name="pixel">The preceding pixel.</param>
    /// <param name="redGreenBlue">The literal red, green and blue bytes.</param>
    /// <returns>The reconstructed pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint ReplaceRedGreenBlue(uint pixel, ReadOnlySpan<byte> redGreenBlue) => PackRedGreenBlue(pixel, redGreenBlue[0], redGreenBlue[1], redGreenBlue[LiteralBlueOffset]);

    /// <summary>Applies the three two-bit differences relative to the preceding pixel.</summary>
    /// <param name="pixel">The preceding pixel.</param>
    /// <param name="tag">The full difference chunk byte.</param>
    /// <returns>The reconstructed pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint ApplyDifference(uint pixel, byte tag) => AddRedGreenBlue(
        pixel,
        ((tag >> DifferenceRedShift) & DifferenceMask) - DifferenceBias,
        ((tag >> DifferenceGreenShift) & DifferenceMask) - DifferenceBias,
        (tag & DifferenceMask) - DifferenceBias);

    /// <summary>Applies the green difference and the differences relative to it.</summary>
    /// <param name="pixel">The preceding pixel.</param>
    /// <param name="green">The biased six-bit green difference.</param>
    /// <param name="relative">The two biased differences relative to green.</param>
    /// <returns>The reconstructed pixel.</returns>
    internal static uint ApplyLuma(uint pixel, int green, byte relative)
    {
        var delta = green - LumaGreenBias;
        return AddRedGreenBlue(pixel, delta + (relative >> LumaRedShift) - LumaRelativeBias, delta, delta + (relative & LumaBlueMask) - LumaRelativeBias);
    }

    /// <summary>Subtracts an eight-bit channel and wraps the result to a signed byte.</summary>
    /// <param name="previous">The preceding packed pixel.</param>
    /// <param name="pixel">The current packed pixel.</param>
    /// <param name="shift">The channel offset in bits.</param>
    /// <returns>The wrapped channel difference.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ChannelDelta(uint previous, uint pixel, int shift) => unchecked((sbyte)((byte)(pixel >> shift) - (byte)(previous >> shift)));

    /// <summary>Adds channel differences, wrapping each colour independently modulo 256.</summary>
    /// <param name="pixel">The preceding pixel.</param>
    /// <param name="red">The red difference.</param>
    /// <param name="green">The green difference.</param>
    /// <param name="blue">The blue difference.</param>
    /// <returns>The reconstructed pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint AddRedGreenBlue(uint pixel, int red, int green, int blue) => PackRedGreenBlue(
        pixel,
        unchecked((byte)((byte)pixel + red)),
        unchecked((byte)((byte)(pixel >> GreenShift) + green)),
        unchecked((byte)((byte)(pixel >> BlueShift) + blue)));

    /// <summary>Combines three colour bytes with the previous alpha byte.</summary>
    /// <param name="pixel">The preceding pixel.</param>
    /// <param name="red">The new red channel.</param>
    /// <param name="green">The new green channel.</param>
    /// <param name="blue">The new blue channel.</param>
    /// <returns>The packed RGBA value.</returns>
    private static uint PackRedGreenBlue(uint pixel, byte red, byte green, byte blue) => (pixel & AlphaMask) | ((uint)blue << BlueShift) | ((uint)green << GreenShift) | red;
}
