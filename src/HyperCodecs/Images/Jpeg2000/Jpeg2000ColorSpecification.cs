// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes how to interpret a layer's colour samples without copying the COLR payload.</summary>
[DebuggerDisplay("{Method}, precedence {Precedence}")]
public readonly ref struct Jpeg2000ColorSpecification
{
    /// <summary>Separates the method, precedence and approximation from the method data.</summary>
    private const int HeaderBytes = 3;

    /// <summary>The length of the H.273 fields: three 16-bit code points and the range byte.</summary>
    private const int ParameterBytes = (sizeof(ushort) + sizeof(ushort) + sizeof(ushort)) + 1;

    /// <summary>The VIDFRNG bit, the most significant bit of the final byte (T.814 Table D.3).</summary>
    private const int FullRangeFlag = 0x80;

    /// <summary>Holds the method, precedence, approximation and method data.</summary>
    private readonly ReadOnlySpan<byte> _box;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000ColorSpecification"/> struct.</summary>
    /// <param name="box">A validated colour specification payload.</param>
    private Jpeg2000ColorSpecification(ReadOnlySpan<byte> box) => _box = box;

    /// <summary>Gets the method used by this declaration.</summary>
    public Jpeg2000ColorMethod Method => _box.IsEmpty ? Jpeg2000ColorMethod.None : (Jpeg2000ColorMethod)_box[0];

    /// <summary>Gets the signed precedence within this colour group. Larger values have higher priority.</summary>
    public sbyte Precedence => _box.IsEmpty ? (sbyte)0 : unchecked((sbyte)_box[1]);

    /// <summary>Gets the approximation code. JPX uses 1 for an exact description and 2 through 4 for progressively coarser approximations.</summary>
    public byte Approximation => _box.IsEmpty ? (byte)0 : _box[HeaderBytes - 1];

    /// <summary>Gets the registered colour space identifier, or zero for a non-enumerated method.</summary>
    public uint EnumeratedColorSpace => Method == Jpeg2000ColorMethod.Enumerated ? BinaryPrimitives.ReadUInt32BigEndian(_box[HeaderBytes..]) : 0;

    /// <summary>Gets the optional enumerated colour parameters following the identifier, such as the JPX Lab range.</summary>
    public ReadOnlySpan<byte> EnumeratedParameters => Method == Jpeg2000ColorMethod.Enumerated ? _box[(HeaderBytes + sizeof(uint))..] : [];

    /// <summary>Gets the explicit JPX CIELab fields, or null when using CIELab defaults or another colour space.</summary>
    public Jpeg2000CieLabParameters? CieLabParameters => EnumeratedColorSpace == (uint)Jpeg2000ColorSpace.CieLab && !EnumeratedParameters.IsEmpty
        ? Jpeg2000CieLabWire.Read(EnumeratedParameters)
        : null;

    /// <summary>Gets the embedded ICC profile bytes, or an empty span for other colour methods.</summary>
    public ReadOnlySpan<byte> IccProfile => Method is Jpeg2000ColorMethod.RestrictedIcc or Jpeg2000ColorMethod.AnyIcc ? _box[HeaderBytes..] : [];

    /// <summary>Gets the 16-byte vendor UUID followed by the vendor data, or an empty span for other methods.</summary>
    public ReadOnlySpan<byte> VendorData => Method == Jpeg2000ColorMethod.Vendor ? _box[HeaderBytes..] : [];

    /// <summary>Gets the H.273 code points of a JPH parameterized declaration, or null for other methods.</summary>
    public Jpeg2000ParameterizedColor? Parameters => Method == Jpeg2000ColorMethod.Parameterized
        ? new(
            BinaryPrimitives.ReadUInt16BigEndian(_box[HeaderBytes..]),
            BinaryPrimitives.ReadUInt16BigEndian(_box[(HeaderBytes + sizeof(ushort))..]),
            BinaryPrimitives.ReadUInt16BigEndian(_box[(HeaderBytes + sizeof(uint))..]),
            (_box[HeaderBytes + ParameterBytes - 1] & FullRangeFlag) != 0)
        : null;

    /// <summary>Reads a bounded colour method and ignores reserved methods (T.801 M.11.7.2–3).</summary>
    /// <param name="box">The complete COLR payload.</param>
    /// <param name="jpx">Whether JPX colour methods are in scope.</param>
    /// <returns>The recognised description, or the default value for an unknown method.</returns>
    /// <exception cref="InvalidDataException">The method header is truncated.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000ColorSpecification Read(ReadOnlySpan<byte> box, bool jpx) => Read(box, jpx, false);

    /// <summary>Reads a bounded colour method for a JP2, JPX or JPH wrapper and ignores methods outside it.</summary>
    /// <param name="box">The complete COLR payload.</param>
    /// <param name="jpx">Whether JPX colour methods are in scope.</param>
    /// <param name="jph">Whether the JPH methods of T.814 D.4 are in scope.</param>
    /// <returns>The recognised description, or the default value for an unknown method.</returns>
    /// <exception cref="InvalidDataException">The method header is truncated or the method data is malformed.</exception>
    internal static Jpeg2000ColorSpecification Read(ReadOnlySpan<byte> box, bool jpx, bool jph)
    {
        if (box.Length < HeaderBytes)
        {
            throw new InvalidDataException("The JPEG 2000 colour specification is truncated.");
        }

        return (Jpeg2000ColorMethod)box[0] switch
        {
            Jpeg2000ColorMethod.Enumerated => ReadEnumeration(box, jpx),
            Jpeg2000ColorMethod.RestrictedIcc => ReadIcc(box),
            Jpeg2000ColorMethod.AnyIcc when jpx || jph => ReadIcc(box),
            Jpeg2000ColorMethod.Vendor when jpx => ReadVendor(box),
            Jpeg2000ColorMethod.Parameterized when jph => ReadParameters(box),
            _ => default,
        };
    }

    /// <summary>Checks the fixed length of the H.273 code points (T.814 D.4.3).</summary>
    /// <param name="box">The colour specification payload.</param>
    /// <returns>The bounded parameterized description.</returns>
    /// <exception cref="InvalidDataException">The method data has the wrong length.</exception>
    private static Jpeg2000ColorSpecification ReadParameters(ReadOnlySpan<byte> box) =>
        box.Length == HeaderBytes + ParameterBytes
            ? new(box)
            : throw new InvalidDataException("Invalid JPH parameterized colour specification length.");

    /// <summary>Checks the identifier and the JP2-only restriction on additional enumeration parameters.</summary>
    /// <param name="box">The colour specification payload.</param>
    /// <param name="jpx">Whether the enumeration can include parameters.</param>
    /// <returns>The bounded colour description.</returns>
    /// <exception cref="InvalidDataException">The enumeration length is invalid for the wrapper.</exception>
    private static Jpeg2000ColorSpecification ReadEnumeration(ReadOnlySpan<byte> box, bool jpx)
    {
        const int Minimum = HeaderBytes + sizeof(uint);
        if (box.Length == Minimum)
        {
            return new(box);
        }

        if (jpx && box.Length > Minimum && HasCompleteParameters(box))
        {
            return new(box);
        }

        throw new InvalidDataException("Invalid JPEG 2000 enumerated colour specification length.");
    }

    /// <summary>Checks the fixed optional CIELab and CIEJab fields (T.801 M.11.7.4).</summary>
    /// <param name="box">The enumerated colour specification with optional parameters.</param>
    /// <returns>Whether any standard fixed parameter set has the required length.</returns>
    private static bool HasCompleteParameters(ReadOnlySpan<byte> box)
    {
        const uint Jab = 19;
        const int JabParameterCount = 6;
        var space = BinaryPrimitives.ReadUInt32BigEndian(box[HeaderBytes..]);
        var parameterBytes = box.Length - HeaderBytes - sizeof(uint);
        return space switch
        {
            (uint)Jpeg2000ColorSpace.CieLab => parameterBytes == Jpeg2000CieLabWire.Length,
            Jab => parameterBytes == JabParameterCount * sizeof(uint),
            _ => true,
        };
    }

    /// <summary>Checks that the embedded ICC profile occupies the complete method data.</summary>
    /// <param name="box">The colour specification payload.</param>
    /// <returns>The bounded ICC description.</returns>
    /// <exception cref="InvalidDataException">The profile size does not match the payload.</exception>
    private static Jpeg2000ColorSpecification ReadIcc(ReadOnlySpan<byte> box)
    {
        const int MinimumProfileLength = 128 + sizeof(uint);
        var profile = box[HeaderBytes..];
        return profile.Length >= MinimumProfileLength && BinaryPrimitives.ReadUInt32BigEndian(profile) == (uint)profile.Length
            ? new(box)
            : throw new InvalidDataException("Invalid JPEG 2000 embedded ICC profile length.");
    }

    /// <summary>Checks that the method contains its complete vendor UUID.</summary>
    /// <param name="box">The colour specification payload.</param>
    /// <returns>The bounded vendor description.</returns>
    /// <exception cref="InvalidDataException">The vendor UUID is truncated.</exception>
    private static Jpeg2000ColorSpecification ReadVendor(ReadOnlySpan<byte> box)
    {
        const int UuidBytes = 16;
        return box.Length >= HeaderBytes + UuidBytes
            ? new(box)
            : throw new InvalidDataException("Truncated JPX vendor colour UUID.");
    }
}
