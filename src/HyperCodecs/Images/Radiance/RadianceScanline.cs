// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Radiance;

/// <summary>Decodes flat, legacy run-length, and planar run-length scanlines.</summary>
internal static class RadianceScanline
{
    /// <summary>The number of bytes in an encoded RGBE pixel.</summary>
    private const int PixelBytes = sizeof(uint);

    /// <summary>The bits in one encoded repeat-count digit.</summary>
    private const int ByteBits = 8;

    /// <summary>The bit count of the legacy repeat accumulator.</summary>
    private const int RepeatBits = sizeof(int) * ByteBits;

    /// <summary>The separator between literal and repeated planar packets.</summary>
    private const int RunBias = 128;

    /// <summary>The most significant bit of a planar scanline length's upper byte.</summary>
    private const byte LengthReservedBit = 0x80;

    /// <summary>The marker byte repeated twice at the start of a planar scanline.</summary>
    private const byte PlanarMarker = 2;

    /// <summary>The offset of the high byte of a planar scanline's length.</summary>
    private const int LengthHighByte = sizeof(ushort);

    /// <summary>The index of the blue component plane.</summary>
    private const int BluePlane = 2;

    /// <summary>The number of mantissa bytes before a legacy word's exponent.</summary>
    private const int MantissaBytes = 3;

    /// <summary>The RGBE exponent bias plus the mantissa's fractional bits.</summary>
    private const int ScaleBias = 128 + ByteBits;

    /// <summary>The offset to the centre of each quantization bin.</summary>
    private const float QuantizationMidpoint = 0.5F;

    /// <summary>The RGB bytes of a legacy run marker as a little-endian integer.</summary>
    private const uint RepeatMarker = 0x00010101;

    /// <summary>The mask that isolates a legacy word's RGB bytes.</summary>
    private const uint RedGreenBlueMask = 0x00FFFFFF;

    /// <summary>The number of bits preceding the exponent in a legacy word.</summary>
    private const int ExponentShift = ByteBits * MantissaBytes;

    /// <summary>The number of bits preceding the blue mantissa in a legacy word.</summary>
    private const int BlueShift = ByteBits * BluePlane;

    /// <summary>The block of pixels decoded between cancellation checks during long runs.</summary>
    private const int CancellationBlockSize = 4096;

    /// <summary>Recognizes and consumes the planar marker and 15-bit length.</summary>
    /// <param name="source">The encoded row, advanced only if the marker matches.</param>
    /// <param name="scanlineLength">The expected length in pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the row uses planar runs.</returns>
    /// <exception cref="InvalidDataException">The encoded scanline is truncated or has an unexpected length.</exception>
    internal static bool TryReadPlanarHeader(ref ReadOnlySpan<byte> source, int scanlineLength, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < PixelBytes)
        {
            throw new InvalidDataException("The Radiance scanline is truncated.");
        }

        if (source[0] != PlanarMarker || source[1] != PlanarMarker || (source[LengthHighByte] & LengthReservedBit) != 0)
        {
            return false;
        }

        if (BinaryPrimitives.ReadUInt16BigEndian(source[LengthHighByte..]) != scanlineLength)
        {
            throw new InvalidDataException("The Radiance planar scanline length does not match the resolution.");
        }

        source = source[PixelBytes..];
        return true;
    }

    /// <summary>Expands component planes and combines them into RGB pixels.</summary>
    /// <param name="source">The encoded component planes, advanced past this scanline.</param>
    /// <param name="planes">Scratch storage for one decoded row of each component.</param>
    /// <param name="destination">The packed RGB buffer.</param>
    /// <param name="output">The location of this scanline's samples in the output.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodePlanar(ref ReadOnlySpan<byte> source, Span<byte> planes, Span<Vector3> destination, RadianceOutputScanline output, CancellationToken cancellationToken)
    {
        var (offset, stride, length) = output;
        for (var plane = 0; plane < PixelBytes; plane++)
        {
            ReadPlane(ref source, planes.Slice(plane * length, length), cancellationToken);
        }

        var red = planes[..length];
        var green = planes.Slice(length, length);
        var blue = planes.Slice(length * BluePlane, length);
        var exponent = planes[^length..];
        for (var index = 0; index < length; index++)
        {
            if ((index & (CancellationBlockSize - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            destination[offset + (stride * index)] = Expand(red[index], green[index], blue[index], exponent[index]);
        }
    }

    /// <summary>Decodes literal pixels and repeated copies of the previous pixel.</summary>
    /// <param name="source">The encoded RGBE words, advanced past this scanline.</param>
    /// <param name="destination">The packed RGB buffer.</param>
    /// <param name="output">The location of this scanline's samples in the output.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodeLegacy(ref ReadOnlySpan<byte> source, Span<Vector3> destination, RadianceOutputScanline output, CancellationToken cancellationToken)
    {
        var (offset, stride, length) = output;
        var index = 0;
        var repeatShift = 0;
        var value = Vector3.Zero;
        while (index < length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var word = BinaryPrimitives.ReadUInt32LittleEndian(Take(ref source, PixelBytes));
            var exponent = (byte)(word >> ExponentShift);
            if ((word & RedGreenBlueMask) == RepeatMarker)
            {
                var repeat = GetRepeatCount(index, length, repeatShift, exponent);
                Fill(destination, new(offset + (stride * index), stride, repeat), value, cancellationToken);
                index += repeat;
                repeatShift += ByteBits;
                continue;
            }

            value = Expand((byte)word, (byte)(word >> ByteBits), (byte)(word >> BlueShift), exponent);
            destination[offset + (stride * index)] = value;
            index++;
            repeatShift = 0;
        }
    }

    /// <summary>Reads one plane without allowing a packet to cross its end.</summary>
    /// <param name="source">The encoded packets, advanced past this plane.</param>
    /// <param name="plane">The decoded component samples.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">A packet is truncated or has an invalid length.</exception>
    private static void ReadPlane(ref ReadOnlySpan<byte> source, Span<byte> plane, CancellationToken cancellationToken)
    {
        while (!plane.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = Take(ref source, 1)[0];
            var repeated = packet > RunBias;
            var count = repeated ? packet - RunBias : packet;
            if (count == 0 || count > plane.Length)
            {
                throw new InvalidDataException("The Radiance planar packet length is invalid.");
            }

            if (repeated)
            {
                plane[..count].Fill(Take(ref source, 1)[0]);
            }
            else
            {
                Take(ref source, count).CopyTo(plane);
            }

            plane = plane[count..];
        }
    }

    /// <summary>Validates a base-256 repeat digit before shifting it into an int.</summary>
    /// <param name="index">The number of pixels decoded so far.</param>
    /// <param name="length">The total number of pixels on this scanline.</param>
    /// <param name="shift">The bit offset for this digit.</param>
    /// <param name="digit">The next byte in the repeat count.</param>
    /// <returns>The number of pixels added by this digit.</returns>
    /// <exception cref="InvalidDataException">The repeat has no preceding pixel or exceeds the scanline.</exception>
    private static int GetRepeatCount(int index, int length, int shift, byte digit)
    {
        if (index == 0 || shift >= RepeatBits || digit > ((length - index) >> shift))
        {
            throw new InvalidDataException("The Radiance legacy repeat count is invalid.");
        }

        return digit << shift;
    }

    /// <summary>Repeats the last legacy pixel along the destination scanline.</summary>
    /// <param name="destination">The packed RGB buffer.</param>
    /// <param name="output">The placement and length of the run.</param>
    /// <param name="value">The RGB sample to repeat.</param>
    /// <param name="cancellationToken">Cancels filling the run.</param>
    private static void Fill(Span<Vector3> destination, RadianceOutputScanline output, Vector3 value, CancellationToken cancellationToken)
    {
        var (offset, stride, length) = output;
        for (var index = 0; index < length; index++)
        {
            if ((index & (CancellationBlockSize - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            destination[offset + (stride * index)] = value;
        }
    }

    /// <summary>Expands mantissas using their shared exponent, with zero exponent denoting black.</summary>
    /// <param name="red">The red mantissa.</param>
    /// <param name="green">The green mantissa.</param>
    /// <param name="blue">The blue mantissa.</param>
    /// <param name="exponent">The biased common exponent.</param>
    /// <returns>The linear RGB pixel.</returns>
    private static Vector3 Expand(byte red, byte green, byte blue, byte exponent)
    {
        if (exponent == 0)
        {
            return Vector3.Zero;
        }

        var scale = MathF.ScaleB(1, exponent - ScaleBias);
        if (Vector128.IsHardwareAccelerated)
        {
            var mantissas = Vector128.Create((float)red, green, blue, 0F);
            return ((mantissas + Vector128.Create(QuantizationMidpoint)) * scale).AsVector3();
        }

        return new((red + QuantizationMidpoint) * scale, (green + QuantizationMidpoint) * scale, (blue + QuantizationMidpoint) * scale);
    }

    /// <summary>Consumes a byte range from the encoded scanline.</summary>
    /// <param name="source">The encoded bytes, advanced by the requested count.</param>
    /// <param name="count">The number of bytes to consume.</param>
    /// <returns>The consumed bytes.</returns>
    /// <exception cref="InvalidDataException">The input does not have enough bytes.</exception>
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> source, int count)
    {
        if (source.Length < count)
        {
            throw new InvalidDataException("The Radiance scanline is truncated.");
        }

        var bytes = source[..count];
        source = source[count..];
        return bytes;
    }
}
