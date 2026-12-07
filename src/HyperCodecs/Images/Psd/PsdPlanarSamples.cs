// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Psd;

/// <summary>Extracts raw Photoshop composite planes from packed RGBA8 pixels.</summary>
internal static class PsdPlanarSamples
{
    /// <summary>The index of the opacity byte within a packed pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Scales a byte to the full sixteen-bit range.</summary>
    private const int WordScale = ushort.MaxValue / byte.MaxValue;

    /// <summary>Rounds an integer quotient by 255 to the nearest integer.</summary>
    private const int RoundDivision = byte.MaxValue / sizeof(ushort);

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits in a word.</summary>
    private const int WordBits = 16;

    /// <summary>Gets the shuffle that places the first group in the first four lanes.</summary>
    private static ReadOnlySpan<byte> FirstGroup =>
        [0x00, 0x04, 0x08, 0x0C, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80];

    /// <summary>Gets the shuffle that places the second group in the next four lanes.</summary>
    private static ReadOnlySpan<byte> SecondGroup =>
        [0x80, 0x80, 0x80, 0x80, 0x00, 0x04, 0x08, 0x0C, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80];

    /// <summary>Gets the shuffle that places the third group in the next four lanes.</summary>
    private static ReadOnlySpan<byte> ThirdGroup =>
        [0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x00, 0x04, 0x08, 0x0C, 0x80, 0x80, 0x80, 0x80];

    /// <summary>Gets the shuffle that places the fourth group in the last four lanes.</summary>
    private static ReadOnlySpan<byte> FourthGroup =>
        [0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x00, 0x04, 0x08, 0x0C];

    /// <summary>Gets the shuffle that swaps the bytes of each sixteen-bit sample.</summary>
    private static ReadOnlySpan<byte> SwappedWords =>
        [0x01, 0x00, 0x03, 0x02, 0x05, 0x04, 0x07, 0x06, 0x09, 0x08, 0x0B, 0x0A, 0x0D, 0x0C, 0x0F, 0x0E];

    /// <summary>Gets the mask that isolates the opacity bytes in four packed pixels.</summary>
    private static ReadOnlySpan<byte> AlphaMask =>
        [0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF];

    /// <summary>Determines whether the composite needs a transparency plane.</summary>
    /// <param name="pixels">Whole packed RGBA8 pixels.</param>
    /// <param name="cancellationToken">Cancels the sample scan.</param>
    /// <returns>Whether any opacity byte is below 255.</returns>
    internal static bool HasTransparency(ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        var offset = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var mask = Vector128.Create(AlphaMask);
            for (; offset <= pixels.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var value = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(pixels), (nuint)offset);
                if ((value & mask) != mask)
                {
                    return true;
                }
            }
        }

        for (; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (pixels[offset + Alpha] != byte.MaxValue)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes a single eight-bit colour channel.</summary>
    /// <param name="pixels">Whole packed RGBA8 pixels.</param>
    /// <param name="destination">Space for one byte per pixel.</param>
    /// <param name="channel">The byte offset of the desired channel in each pixel.</param>
    internal static void WriteBytes(ReadOnlySpan<byte> pixels, Span<byte> destination, int channel)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= destination.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                Gather(pixels[(index * ImageSize.PixelBytes)..], channel).CopyTo(destination[index..]);
            }
        }

        for (; index < destination.Length; index++)
        {
            destination[index] = pixels[(index * ImageSize.PixelBytes) + channel];
        }
    }

    /// <summary>Writes one sixteen-bit colour or transparency channel.</summary>
    /// <param name="pixels">Whole packed RGBA8 pixels.</param>
    /// <param name="destination">Space for one big-endian word per pixel.</param>
    /// <param name="channel">The byte offset of the desired channel in each pixel.</param>
    internal static void WriteWords(ReadOnlySpan<byte> pixels, Span<byte> destination, int channel)
    {
        var count = destination.Length / sizeof(ushort);
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= count - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                WriteWordBlock(pixels[(index * ImageSize.PixelBytes)..], destination[(index * sizeof(ushort))..], channel);
            }
        }

        for (; index < count; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            var value = pixels[offset + channel];
            var alpha = pixels[offset + Alpha];
            var sample = channel == Alpha || alpha == 0
                ? value * WordScale
                : ushort.MaxValue - ((((byte.MaxValue - value) * alpha * WordScale) + RoundDivision) / byte.MaxValue);
            BinaryPrimitives.WriteUInt16BigEndian(destination[(index * sizeof(ushort))..], (ushort)sample);
        }
    }

    /// <summary>Gathers the same byte from sixteen packed pixels.</summary>
    /// <param name="pixels">At least sixteen whole packed pixels.</param>
    /// <param name="channel">The byte offset of the desired channel.</param>
    /// <returns>The requested bytes in scanline order.</returns>
    private static Vector128<byte> Gather(ReadOnlySpan<byte> pixels, int channel)
    {
        ref var source = ref MemoryMarshal.GetReference(pixels);
        var width = (nuint)Vector128<byte>.Count;
        var offset = Vector128.Create((byte)channel);
        var first = Vector128.Shuffle(Vector128.LoadUnsafe(ref source), Vector128.Create(FirstGroup) + offset);
        var second = Vector128.Shuffle(Vector128.LoadUnsafe(ref source, width), Vector128.Create(SecondGroup) + offset);
        var third = Vector128.Shuffle(Vector128.LoadUnsafe(ref source, width + width), Vector128.Create(ThirdGroup) + offset);
        var fourth = Vector128.Shuffle(Vector128.LoadUnsafe(ref source, width + width + width), Vector128.Create(FourthGroup) + offset);
        return first | second | third | fourth;
    }

    /// <summary>Uses source precision for a group of colour words and leaves opacity linear.</summary>
    /// <param name="pixels">At least sixteen whole packed pixels.</param>
    /// <param name="destination">The output span for at least sixteen sample words.</param>
    /// <param name="channel">The byte offset of the desired channel.</param>
    private static void WriteWordBlock(ReadOnlySpan<byte> pixels, Span<byte> destination, int channel)
    {
        var values = Gather(pixels, channel);
        var lower = Vector128.WidenLower(values);
        var upper = Vector128.WidenUpper(values);
        if (channel == Alpha)
        {
            var scale = Vector128.Create((ushort)WordScale);
            WriteBigEndian(lower * scale, destination);
            WriteBigEndian(upper * scale, destination[Vector128<byte>.Count..]);
            return;
        }

        var opacities = Gather(pixels, Alpha);
        WriteBigEndian(Matte(lower, Vector128.WidenLower(opacities)), destination);
        WriteBigEndian(Matte(upper, Vector128.WidenUpper(opacities)), destination[Vector128<byte>.Count..]);
    }

    /// <summary>Blends visible colours over white and retains hidden colours at zero opacity.</summary>
    /// <param name="values">The original byte samples widened to words.</param>
    /// <param name="alpha">The original opacity bytes widened to words.</param>
    /// <returns>The sixteen-bit composite samples.</returns>
    private static Vector128<ushort> Matte(Vector128<ushort> values, Vector128<ushort> alpha)
    {
        // Photoshop composites use a white matte. Extra precision preserves the input when removing it.
        var product = (Vector128.Create((ushort)byte.MaxValue) - values) * alpha;
        var scaled = Vector128.Narrow(ScaleProduct(Vector128.WidenLower(product)), ScaleProduct(Vector128.WidenUpper(product)));
        var matte = Vector128.Create(ushort.MaxValue) - scaled;
        return Vector128.ConditionalSelect(Vector128.Equals(alpha, Vector128<ushort>.Zero), values * Vector128.Create((ushort)WordScale), matte);
    }

    /// <summary>Computes round(product × 257 / 255) for byte products no greater than 65025.</summary>
    /// <param name="product">The product of two byte samples in each lane.</param>
    /// <returns>The rounded quotient in each lane.</returns>
    private static Vector128<uint> ScaleProduct(Vector128<uint> product)
    {
        var numerator = (product * Vector128.Create((uint)WordScale)) + Vector128.Create((uint)RoundDivision);
        var estimate = (numerator + (numerator >> ByteBits) + (numerator >> WordBits)) >> ByteBits;
        var divisor = Vector128.Create((uint)byte.MaxValue);

        // The three terms of the geometric series underestimate the quotient by at most one.
        var needsOne = Vector128.GreaterThanOrEqual(numerator - (estimate * divisor), divisor);
        return estimate + (needsOne & Vector128.Create(1U));
    }

    /// <summary>Stores sample words in Photoshop byte order.</summary>
    /// <param name="values">The host-order samples.</param>
    /// <param name="destination">At least one vector of output space.</param>
    private static void WriteBigEndian(Vector128<ushort> values, Span<byte> destination)
    {
        var bytes = values.AsByte();
        if (BitConverter.IsLittleEndian)
        {
            bytes = Vector128.Shuffle(bytes, Vector128.Create(SwappedWords));
        }

        bytes.CopyTo(destination);
    }
}
