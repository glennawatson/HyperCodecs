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
    /// <param name="token">Cancels parsing the embedded profile.</param>
    /// <param name="transform">The matrix or grayscale transform for restricted ICC, if present.</param>
    /// <param name="colorSpace">The enumerated space, or Automatic for ICC or an ignored declaration.</param>
    /// <returns>The number of colour channels, or zero to ignore this box.</returns>
    /// <exception cref="InvalidDataException">The declaration is truncated or the restricted profile is malformed.</exception>
    internal static int Read(ReadOnlySpan<byte> box, CancellationToken token, out IccMatrixTransform transform, out Jpeg2000ColorSpace colorSpace)
    {
        transform = default;
        colorSpace = default;
        var description = Jpeg2000ColorSpecification.Read(box, jpx: false);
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

            default:
                {
                    return 0;
                }
        }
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
