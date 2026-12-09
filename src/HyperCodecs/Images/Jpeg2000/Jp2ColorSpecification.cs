// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Interprets COLR enumeration and restricted ICC profiles (T.800 I.5.3.3).</summary>
internal static class Jp2ColorSpecification
{
    /// <summary>The ICC Profile Connection Space required by a restricted JP2 profile.</summary>
    private const uint Xyz = 0x58595A20;

    /// <summary>Reads one supported colour declaration, ignoring reserved JP2 methods.</summary>
    /// <param name="box">The complete COLR box payload.</param>
    /// <param name="jph">Whether the JPH methods of T.814 D.4 apply.</param>
    /// <param name="token">Cancels parsing the embedded profile.</param>
    /// <param name="transform">The matrix or grayscale transform for an ICC profile, if present.</param>
    /// <param name="colorSpace">The enumerated or mapped space, or Automatic for ICC or an ignored declaration.</param>
    /// <returns>The number of colour channels, or zero to ignore this box.</returns>
    /// <exception cref="InvalidDataException">The declaration is truncated or the restricted profile is malformed.</exception>
    /// <exception cref="NotSupportedException">A JPH ICC profile does not use the XYZ connection space.</exception>
    internal static int Read(ReadOnlySpan<byte> box, bool jph, CancellationToken token, out IccMatrixTransform transform, out Jpeg2000ColorSpace colorSpace)
    {
        transform = default;
        colorSpace = default;
        var description = Jpeg2000ColorSpecification.Read(box, false, jph);
        switch (description.Method)
        {
            case Jpeg2000ColorMethod.Enumerated:
                {
                    colorSpace = (Jpeg2000ColorSpace)description.EnumeratedColorSpace;
                    return ReadEnumeration(colorSpace);
                }

            case Jpeg2000ColorMethod.RestrictedIcc:
                {
                    transform = ReadProfile(description.IccProfile, token);
                    return transform.ChannelCount;
                }

            case Jpeg2000ColorMethod.AnyIcc:
                {
                    transform = ReadAnyProfile(description.IccProfile, token);
                    return transform.ChannelCount;
                }

            case Jpeg2000ColorMethod.Parameterized:
                {
                    colorSpace = MapParameters(description.Parameters.GetValueOrDefault());
                    return colorSpace == Jpeg2000ColorSpace.Automatic ? 0 : Jpeg2000Header.ColorComponents;
                }

            default:
                {
                    return 0;
                }
        }
    }

    /// <summary>Maps the H.273 code points that equal a JP2 enumerated space (T.814 D.4.3).</summary>
    /// <param name="parameters">The H.273 code points.</param>
    /// <returns>sRGB for BT.709 primaries, the sRGB transfer function and identity matrix; sYCC for the same with a BT.601 matrix; otherwise Automatic.</returns>
    internal static Jpeg2000ColorSpace MapParameters(Jpeg2000ParameterizedColor parameters)
    {
        const ushort Bt709Primaries = 1;
        const ushort SrgbTransfer = 13;
        const ushort Identity = 0;
        const ushort Bt470Matrix = 5;
        const ushort Bt601Matrix = 6;
        var srgbBased = parameters.ColorPrimaries == Bt709Primaries && parameters.TransferCharacteristics == SrgbTransfer && parameters.FullRange;
        return srgbBased
            ? parameters.MatrixCoefficients switch
            {
                Identity => Jpeg2000ColorSpace.Srgb,
                Bt470Matrix or Bt601Matrix => Jpeg2000ColorSpace.Sycc,
                _ => Jpeg2000ColorSpace.Automatic,
            }
            : Jpeg2000ColorSpace.Automatic;
    }

    /// <summary>Validates the bounded ICC data and selects its device-to-XYZ matrix or tone curve.</summary>
    /// <param name="source">The complete profile in the COLR payload.</param>
    /// <param name="token">Cancels parsing the ICC tag table.</param>
    /// <returns>The validated device colour transform.</returns>
    /// <exception cref="InvalidDataException">The profile does not use an XYZ connection space.</exception>
    internal static IccMatrixTransform ReadProfile(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var profile = IccProfile.Read(source, token);
        if (profile.Header.ProfileConnectionSpace != Xyz)
        {
            throw new InvalidDataException("A restricted JP2 ICC profile must use the XYZ connection space.");
        }

        return IccMatrixTransform.Read(profile, token);
    }

    /// <summary>Reads a JPH any-ICC profile through the same matrix and tone-curve path as a restricted profile.</summary>
    /// <param name="source">The complete profile.</param>
    /// <param name="token">Cancels parsing the ICC tag table.</param>
    /// <returns>The validated device colour transform.</returns>
    /// <exception cref="NotSupportedException">The profile uses another connection space, which T.814 D.4.2 permits but this renderer does not convert.</exception>
    private static IccMatrixTransform ReadAnyProfile(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var profile = IccProfile.Read(source, token);
        if (profile.Header.ProfileConnectionSpace != Xyz)
        {
            throw new NotSupportedException("JPH ICC profiles are rendered only with the XYZ connection space.");
        }

        return IccMatrixTransform.Read(profile, token);
    }

    /// <summary>Reads an enumerated JP2 colour space.</summary>
    /// <param name="space">The colour space enumeration.</param>
    /// <returns>The number of colour channels.</returns>
    /// <exception cref="NotSupportedException">The enumerated space cannot be converted.</exception>
    private static int ReadEnumeration(Jpeg2000ColorSpace space) => space switch
    {
        Jpeg2000ColorSpace.Srgb or Jpeg2000ColorSpace.Sycc => Jpeg2000Header.ColorComponents,
        Jpeg2000ColorSpace.Grayscale => 1,
        _ => throw new NotSupportedException("The enumerated JP2 colour space is not supported."),
    };
}
