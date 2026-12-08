// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Radiance;

/// <summary>Quantizes linear samples to the shared-exponent pixel representation.</summary>
internal static class RadianceQuantizer
{
    /// <summary>The bias of the exponent byte.</summary>
    private const int ExponentBias = 128;

    /// <summary>The scaling factor for each normalized eight-bit mantissa.</summary>
    private const float MantissaScale = 256F;

    /// <summary>The shift between bytes in a packed RGBE word.</summary>
    private const int ByteBits = 8;

    /// <summary>The index of the blue component within the input pixel.</summary>
    private const int BlueIndex = 2;

    /// <summary>The shift of the exponent above the three mantissas.</summary>
    private const int ExponentShift = ByteBits * (ImageSize.PixelBytes - 1);

    /// <summary>The shift of the blue mantissa above red and green.</summary>
    private const int BlueShift = ByteBits * BlueIndex;

    /// <summary>Checks cancellation after this many source pixels.</summary>
    private const int CancellationBlockPixels = 4_096;

    /// <summary>The smallest normalizable RGBE sample, 2 to the power of -128.</summary>
    private static readonly float MinimumSample = BitConverter.UInt32BitsToSingle(0x00200000U);

    /// <summary>The first positive sample that needs the reserved exponent beyond 255.</summary>
    private static readonly float MaximumExclusive = BitConverter.UInt32BitsToSingle(0x7F000000U);

    /// <summary>Validates and quantizes exact linear pixels.</summary>
    /// <param name="pixels">Packed linear RGB samples, three per pixel.</param>
    /// <param name="target">The output bytes, four per pixel.</param>
    /// <param name="cancellationToken">Cancels quantization.</param>
    /// <exception cref="ArgumentOutOfRangeException">An input component cannot be represented in RGBE.</exception>
    internal static void WriteLinear(ReadOnlySpan<Vector3> pixels, Span<byte> target, CancellationToken cancellationToken)
    {
        for (var index = 0; index < pixels.Length; index++)
        {
            if ((index & (CancellationBlockPixels - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var redGreenBlue = pixels[index];
            var minimum = MathF.Min(redGreenBlue.X, MathF.Min(redGreenBlue.Y, redGreenBlue.Z));
            var maximum = Maximum(redGreenBlue);
            ArgumentOutOfRangeException.ThrowIfLessThan(minimum, 0F, nameof(pixels));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(maximum, MaximumExclusive, nameof(pixels));
            BinaryPrimitives.WriteUInt32LittleEndian(target[(index * sizeof(uint))..], Pack(redGreenBlue, maximum));
        }
    }

    /// <summary>Linearizes sRGB samples before quantization and ignores alpha.</summary>
    /// <param name="pixels">The exact straight RGBA8 bytes.</param>
    /// <param name="target">The output bytes, four per pixel.</param>
    /// <param name="cancellationToken">Cancels quantization.</param>
    internal static void WriteRedGreenBlueAlpha(ReadOnlySpan<byte> pixels, Span<byte> target, CancellationToken cancellationToken)
    {
        const int CancellationBlockBytes = CancellationBlockPixels * ImageSize.PixelBytes;
        var lookup = RadianceSrgb.Samples;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            if ((offset & (CancellationBlockBytes - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var redGreenBlue = new Vector3(lookup[pixels[offset]], lookup[pixels[offset + 1]], lookup[pixels[offset + BlueIndex]]);
            BinaryPrimitives.WriteUInt32LittleEndian(target[offset..], Pack(redGreenBlue, Maximum(redGreenBlue)));
        }
    }

    /// <summary>Gets the largest component, which determines the common exponent.</summary>
    /// <param name="redGreenBlue">The linear pixel.</param>
    /// <returns>The maximum component.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Maximum(Vector3 redGreenBlue) => MathF.Max(redGreenBlue.X, MathF.Max(redGreenBlue.Y, redGreenBlue.Z));

    /// <summary>Forms an RGBE word, in little-endian byte order.</summary>
    /// <param name="redGreenBlue">The valid linear pixel.</param>
    /// <param name="maximum">Its largest component.</param>
    /// <returns>The packed mantissas and biased exponent.</returns>
    private static uint Pack(Vector3 redGreenBlue, float maximum)
    {
        if (maximum < MinimumSample)
        {
            return 0;
        }

        var exponent = MathF.ILogB(maximum) + 1;
        var bias = (uint)(exponent + ExponentBias) << ExponentShift;

        // Normalize before scaling the mantissas to keep the multiplier finite for subnormal input.
        var factor = MathF.ScaleB(1F, -exponent);
        if (Vector128.IsHardwareAccelerated)
        {
            var normalized = Vector128.Create(redGreenBlue.X, redGreenBlue.Y, redGreenBlue.Z, 0F) * factor;
            var mantissas = Vector128.ConvertToInt32(normalized * MantissaScale);
            return bias | (uint)mantissas.GetElement(0) | ((uint)mantissas.GetElement(1) << ByteBits) | ((uint)mantissas.GetElement(BlueIndex) << BlueShift);
        }

        return bias
            | ((uint)((redGreenBlue.X * factor) * MantissaScale))
            | (((uint)((redGreenBlue.Y * factor) * MantissaScale)) << ByteBits)
            | (((uint)((redGreenBlue.Z * factor) * MantissaScale)) << BlueShift);
    }
}
