// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Ktx;

/// <summary>Converts uncompressed texel rows to packed RGBA8.</summary>
internal static class KtxTexelRows
{
    /// <summary>The byte offset of the blue channel.</summary>
    private const int Blue = 2;

    /// <summary>The byte offset of the alpha channel.</summary>
    private const int Alpha = 3;

    /// <summary>The specified bits per byte for this layout.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The specified bits per nibble for this layout.</summary>
    private const int BitsPerNibble = 4;

    /// <summary>The specified nibble for this layout.</summary>
    private const int Nibble = 0x0F;

    /// <summary>The rounding bias when reducing 16-bit samples to bytes.</summary>
    private const int RoundUInt16 = 128;

    /// <summary>The scale divisor when reducing 16-bit samples to bytes.</summary>
    private const int UInt16ToByte = 257;

    /// <summary>The byte value for full opacity.</summary>
    private const uint Opaque = 0xFF000000;

    /// <summary>The SIMD shuffle indices for RGB input.</summary>
    private static readonly Vector128<byte> RedGreenBlueIndices =
        Vector128.Create((byte)0x00, 0x01, 0x02, 0xFF, 0x03, 0x04, 0x05, 0xFF, 0x06, 0x07, 0x08, 0xFF, 0x09, 0x0A, 0x0B, 0xFF);

    /// <summary>The SIMD shuffle indices for BGR input.</summary>
    private static readonly Vector128<byte> BlueGreenRedIndices =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0xFF, 0x05, 0x04, 0x03, 0xFF, 0x08, 0x07, 0x06, 0xFF, 0x0B, 0x0A, 0x09, 0xFF);

    /// <summary>The lanes set for opaque alpha in a packed output row.</summary>
    private static readonly Vector128<byte> OpaqueMask =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Converts an entire KTX texel row, excluding its optional alignment bytes.</summary>
    /// <param name="source">The stored row.</param>
    /// <param name="destination">The exact RGBA row.</param>
    /// <param name="format">The physical texel layout.</param>
    /// <param name="bigEndian">Whether multibyte samples are big-endian.</param>
    internal static void Convert(ReadOnlySpan<byte> source, Span<byte> destination, KtxPixelFormat format, bool bigEndian)
    {
        if (format.IsRedGreenBlueAlpha8)
        {
            source[..destination.Length].CopyTo(destination);
            return;
        }

        var pixelCount = destination.Length / ImageSize.PixelBytes;
        source = source[..(pixelCount * format.TexelBytes)];
        var consumed = ConvertVectors(source, destination, format);
        for (var pixel = consumed; pixel < pixelCount; pixel++)
        {
            var texel = source[(pixel * format.TexelBytes)..];
            var redGreenBlueAlpha = format.ComponentBytes == 0
                ? Unpack(ReadUInt16(texel, bigEndian), format.PackedFields)
                : ReadComponents(texel, format, bigEndian);
            BinaryPrimitives.WriteUInt32LittleEndian(destination[(pixel * ImageSize.PixelBytes)..], redGreenBlueAlpha);
        }
    }

    /// <summary>Shuffles four RGB, BGR, or BGRA texels at once when hardware SIMD is available.</summary>
    /// <param name="source">The stored bytes, excluding row padding.</param>
    /// <param name="destination">The packed RGBA row.</param>
    /// <param name="format">The stored texel layout.</param>
    /// <returns>The number of pixels written in complete vectors.</returns>
    private static int ConvertVectors(ReadOnlySpan<byte> source, Span<byte> destination, KtxPixelFormat format) => !Vector128.IsHardwareAccelerated || format.ComponentBytes != 1
        ? 0
        : format.Channels switch
        {
            KtxChannels.RedGreenBlue => ShuffleVectors(source, destination, RedGreenBlueIndices, OpaqueMask, format.TexelBytes),
            KtxChannels.BlueGreenRed => ShuffleVectors(source, destination, BlueGreenRedIndices, OpaqueMask, format.TexelBytes),
            KtxChannels.BlueGreenRedAlpha => ShuffleVectors(source, destination, PackedRedGreenBlueAlphaSamples.RedBlueSwap, default, format.TexelBytes),
            _ => 0,
        };

    /// <summary>Applies a four-pixel byte permutation and optional opaque alpha.</summary>
    /// <param name="source">The input bytes without padding.</param>
    /// <param name="destination">The output bytes.</param>
    /// <param name="indices">The byte selectors for a vector.</param>
    /// <param name="alpha">The alpha channels to set.</param>
    /// <param name="texelBytes">The number of stored bytes per texel.</param>
    /// <returns>The input pixels consumed.</returns>
    private static int ShuffleVectors(
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        Vector128<byte> indices,
        Vector128<byte> alpha,
        int texelBytes)
    {
        var vectorWidth = Vector128<byte>.Count;
        var pixelsPerVector = vectorWidth / ImageSize.PixelBytes;
        var consumed = 0;
        var inputBytes = pixelsPerVector * texelBytes;
        while (source.Length >= vectorWidth)
        {
            var samples = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
            (Vector128.Shuffle(samples, indices) | alpha).StoreUnsafe(ref MemoryMarshal.GetReference(destination));
            source = source[inputBytes..];
            destination = destination[vectorWidth..];
            consumed += pixelsPerVector;
        }

        return consumed;
    }

    /// <summary>Reads reductions from unsigned byte or unsigned word components.</summary>
    /// <param name="source">The stored bytes beginning at the texel.</param>
    /// <param name="format">The stored component layout.</param>
    /// <param name="bigEndian">Whether words are big-endian.</param>
    /// <returns>The packed RGBA8 pixel.</returns>
    private static uint ReadComponents(ReadOnlySpan<byte> source, KtxPixelFormat format, bool bigEndian)
    {
        var step = format.ComponentBytes;
        var first = ReadComponent(source, step, bigEndian);
        var channels = format.Channels;

        // An if chain keeps every outcome reachable; a switch over this enum adds an out-of-range test that no valid format can take.
        if (channels == KtxChannels.Red)
        {
            return Opaque | first;
        }

        if (channels == KtxChannels.RedGreen)
        {
            return Opaque | first | (ReadComponent(source[step..], step, bigEndian) << BitsPerByte);
        }

        if (channels == KtxChannels.Alpha)
        {
            return first << (Alpha * BitsPerByte);
        }

        if (channels == KtxChannels.Luminance)
        {
            return Opaque | Pack(first, first, first);
        }

        return channels == KtxChannels.LuminanceAlpha
            ? Pack(first, first, first) | (ReadComponent(source[step..], step, bigEndian) << (Alpha * BitsPerByte))
            : ReadRedGreenBlue(source, format, first, bigEndian);
    }

    /// <summary>Reads RGB or BGR components with optional alpha.</summary>
    /// <param name="source">The stored bytes beginning at the texel.</param>
    /// <param name="format">The stored component layout.</param>
    /// <param name="first">The reduced first color component.</param>
    /// <param name="bigEndian">Whether words are big-endian.</param>
    /// <returns>The packed RGBA8 pixel.</returns>
    private static uint ReadRedGreenBlue(ReadOnlySpan<byte> source, KtxPixelFormat format, uint first, bool bigEndian)
    {
        var step = format.ComponentBytes;
        var green = ReadComponent(source[step..], step, bigEndian);
        var third = ReadComponent(source[(Blue * step)..], step, bigEndian);
        var alpha = format.Channels is KtxChannels.RedGreenBlueAlpha or KtxChannels.BlueGreenRedAlpha
            ? ReadComponent(source[(Alpha * step)..], step, bigEndian) << (Alpha * BitsPerByte)
            : Opaque;
        return alpha | (format.Channels is KtxChannels.BlueGreenRed or KtxChannels.BlueGreenRedAlpha ? Pack(third, green, first) : Pack(first, green, third));
    }

    /// <summary>Combines three color components into the lower three bytes of an RGBA word.</summary>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <returns>The packed color components.</returns>
    private static uint Pack(uint red, uint green, uint blue) => red | (green << BitsPerByte) | (blue << (Blue * BitsPerByte));

    /// <summary>Reads one stored component and rounds it to eight bits.</summary>
    /// <param name="source">The bytes at the component.</param>
    /// <param name="componentBytes">The stored component width.</param>
    /// <param name="bigEndian">Whether 16-bit values are big-endian.</param>
    /// <returns>The eight-bit sample.</returns>
    private static uint ReadComponent(ReadOnlySpan<byte> source, int componentBytes, bool bigEndian) =>
        componentBytes == 1 ? source[0] : (uint)((ReadUInt16(source, bigEndian) + RoundUInt16) / UInt16ToByte);

    /// <summary>Reads a 16-bit value in file byte order.</summary>
    /// <param name="source">The bytes at the value.</param>
    /// <param name="bigEndian">Whether the value is big-endian.</param>
    /// <returns>The value.</returns>
    private static ushort ReadUInt16(ReadOnlySpan<byte> source, bool bigEndian) => bigEndian
        ? BinaryPrimitives.ReadUInt16BigEndian(source)
        : BinaryPrimitives.ReadUInt16LittleEndian(source);

    /// <summary>Expands packed 16-bit unsigned normalized channels to RGBA8.</summary>
    /// <param name="sample">The packed texel.</param>
    /// <param name="fields">RGBA widths and bit offsets.</param>
    /// <returns>The expanded pixel.</returns>
    private static uint Unpack(ushort sample, uint fields) =>
        Pack(
            ExpandField(sample, (byte)fields, 0),
            ExpandField(sample, (byte)(fields >> BitsPerByte), 0),
            ExpandField(sample, (byte)(fields >> (Blue * BitsPerByte)), 0))
        | (ExpandField(sample, (byte)(fields >> (Alpha * BitsPerByte)), byte.MaxValue) << (Alpha * BitsPerByte));

    /// <summary>Extracts and rounds one unsigned normalized field.</summary>
    /// <param name="sample">The packed texel.</param>
    /// <param name="descriptor">The high-nibble shift and low-nibble width.</param>
    /// <param name="missing">The value of an absent component.</param>
    /// <returns>The eight-bit component.</returns>
    private static uint ExpandField(ushort sample, byte descriptor, uint missing)
    {
        var maximum = (1 << (descriptor & Nibble)) - 1;
        if (maximum == 0)
        {
            return missing;
        }

        var extracted = (sample >> (descriptor >> BitsPerNibble)) & maximum;
        return (uint)(((extracted * byte.MaxValue) + (maximum / sizeof(ushort))) / maximum);
    }
}
