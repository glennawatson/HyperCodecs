// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes the native sample range of a JPEG 2000 component.</summary>
/// <param name="Bits">The bits per reconstructed sample, including the sign bit.</param>
/// <param name="Signed">Whether JPEG 2000 omits the unsigned level shift.</param>
[DebuggerDisplay("{Bits} bits, signed = {Signed}")]
public readonly record struct Jpeg2000SamplePrecision(int Bits, bool Signed)
{
    /// <summary>The number of bits in an eight-bit sample and in the wire byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The number of bits in a native two-byte sample.</summary>
    internal const int WordBits = sizeof(ushort) * ByteBits;

    /// <summary>The maximum sample precision supported by the 32-bit native planar path.</summary>
    internal const int MaximumNativeBits = 24;

    /// <summary>The greatest component precision in a T.800 SIZ descriptor.</summary>
    internal const int MaximumDeclaredBits = 38;

    /// <summary>The sign flag in a JPEG 2000 component descriptor.</summary>
    private const int SignFlag = 0x80;

    /// <summary>Gets the magnitude used for the level shift in T.800 G.1.2.</summary>
    internal int Midpoint => 1 << (Bits - 1);

    /// <summary>Gets the full range used for scaling a direct channel to RGBA8.</summary>
    internal int Maximum => (1 << Bits) - 1;

    /// <summary>Gets the SIZ or BPCC wire descriptor (T.800 Table A.10).</summary>
    internal byte Descriptor => (byte)((Bits - 1) | (Signed ? SignFlag : 0));

    /// <summary>Gets the multiplier converting the normalized inverse quantizer output to component units.</summary>
    internal float LossyScale => MathF.ScaleB(1F, Bits - ByteBits);

    /// <summary>Reads precision and signedness from an SIZ component descriptor (T.800 Table A.10).</summary>
    /// <param name="descriptor">Ssiz for one component.</param>
    /// <returns>The component's precision and sign.</returns>
    internal static Jpeg2000SamplePrecision Read(byte descriptor) => new((descriptor & (SignFlag - 1)) + 1, (descriptor & SignFlag) != 0);
}
