// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Reads the ICC matrix columns and device-to-profile connection space curves.</summary>
internal static class IccMatrixTags
{
    /// <summary>The red-green-blue device space.</summary>
    private const uint RedGreenBlue = IccDeviceSpace.RedGreenBlue;

    /// <summary>The grayscale device space.</summary>
    private const uint Gray = IccDeviceSpace.Gray;

    /// <summary>The XYZ profile connection space and tag type signature.</summary>
    private const uint Xyz = 0x58595A20;

    /// <summary>The CIELAB profile connection space signature.</summary>
    private const uint Lab = 0x4C616220;

    /// <summary>The scanner or input profile class.</summary>
    private const uint InputClass = 0x73636E72;

    /// <summary>The monitor or display profile class.</summary>
    private const uint DisplayClass = 0x6D6E7472;

    /// <summary>The printer or output profile class.</summary>
    private const uint OutputClass = 0x70727472;

    /// <summary>The color space conversion profile class.</summary>
    private const uint ColorSpaceClass = 0x73706163;

    /// <summary>The red tone reproduction curve signature.</summary>
    private const uint RedCurve = 0x72545243;

    /// <summary>The green tone reproduction curve signature.</summary>
    private const uint GreenCurve = 0x67545243;

    /// <summary>The blue tone reproduction curve signature.</summary>
    private const uint BlueCurve = 0x62545243;

    /// <summary>The grayscale tone reproduction curve signature.</summary>
    private const uint GrayCurve = 0x6B545243;

    /// <summary>The red matrix column signature.</summary>
    private const uint RedColumn = 0x7258595A;

    /// <summary>The green matrix column signature.</summary>
    private const uint GreenColumn = 0x6758595A;

    /// <summary>The blue matrix column signature.</summary>
    private const uint BlueColumn = 0x6258595A;

    /// <summary>The fixed D50 X value in the ICC profile connection space header.</summary>
    private const double D50X = 0xF6D6 / 65_536.0;

    /// <summary>The fixed D50 Z value in the ICC profile connection space header.</summary>
    private const double D50Z = 0xD32D / 65_536.0;

    /// <summary>Selects the matrix or grayscale model explicitly described by the profile's tags.</summary>
    /// <param name="profile">The validated profile.</param>
    /// <param name="adjustment">The optional XYZ mapping applied after conversion.</param>
    /// <param name="cancellationToken">Cancels tag reading.</param>
    /// <returns>The transform into D50 XYZ.</returns>
    /// <exception cref="NotSupportedException">The profile does not provide a supported device class or transform.</exception>
    internal static IccMatrixTransform Read(IccProfile profile, scoped in IccProfileConnectionSpaceAdjustment adjustment, CancellationToken cancellationToken)
    {
        var header = profile.Header;
        if (header.DeviceClass is not (InputClass or DisplayClass or OutputClass or ColorSpaceClass))
        {
            throw new NotSupportedException("The ICC device class is not supported for matrix or grayscale transforms.");
        }

        return header.ColorSpace switch
        {
            RedGreenBlue when header.ProfileConnectionSpace == Xyz => ReadRedGreenBlue(profile, adjustment, cancellationToken),
            Gray when header.ProfileConnectionSpace is Xyz or Lab => ReadGray(profile, adjustment, cancellationToken),
            _ => throw new NotSupportedException("The ICC device and connection space combination is not supported."),
        };
    }

    /// <summary>Reads the three red-green-blue matrix columns and their tone reproduction curves.</summary>
    /// <param name="profile">A profile with red-green-blue device data and an XYZ profile connection space.</param>
    /// <param name="adjustment">The optional XYZ mapping applied after conversion.</param>
    /// <param name="cancellationToken">Cancels the tag reads.</param>
    /// <returns>The red-green-blue matrix transform.</returns>
    private static IccMatrixTransform ReadRedGreenBlue(IccProfile profile, scoped in IccProfileConnectionSpaceAdjustment adjustment, CancellationToken cancellationToken) =>
        new(
            IccTransformModel.RedGreenBlue,
            ReadColumn(profile, RedCurve, RedColumn, cancellationToken),
            ReadColumn(profile, GreenCurve, GreenColumn, cancellationToken),
            ReadColumn(profile, BlueCurve, BlueColumn, cancellationToken),
            adjustment);

    /// <summary>Reads a grayscale curve relative to the D50 connection space white point.</summary>
    /// <param name="profile">A profile with grayscale device data.</param>
    /// <param name="adjustment">The optional XYZ mapping applied after conversion.</param>
    /// <param name="cancellationToken">Cancels the tag read.</param>
    /// <returns>The grayscale transform.</returns>
    private static IccMatrixTransform ReadGray(IccProfile profile, scoped in IccProfileConnectionSpaceAdjustment adjustment, CancellationToken cancellationToken)
    {
        var curve = IccCurveReader.Read(GetRequiredTag(profile, GrayCurve, cancellationToken), cancellationToken);
        var model = profile.Header.ProfileConnectionSpace == Xyz ? IccTransformModel.GrayXyz : IccTransformModel.GrayLab;
        return new(model, new(curve, new(D50X, 1, D50Z)), default, default, adjustment);
    }

    /// <summary>Pairs one transfer curve with its signed XYZ matrix column.</summary>
    /// <param name="profile">The validated matrix profile.</param>
    /// <param name="curveSignature">The signature of the channel's curve tag.</param>
    /// <param name="columnSignature">The signature of the channel's matrix colorant tag.</param>
    /// <param name="cancellationToken">Cancels the tag reads.</param>
    /// <returns>The channel conversion parameters.</returns>
    /// <exception cref="InvalidDataException">The profile does not contain a valid XYZ colorant or tone curve.</exception>
    private static IccMatrixColumn ReadColumn(IccProfile profile, uint curveSignature, uint columnSignature, CancellationToken cancellationToken)
    {
        var curve = IccCurveReader.Read(GetRequiredTag(profile, curveSignature, cancellationToken), cancellationToken);
        var colorant = GetRequiredTag(profile, columnSignature, cancellationToken);
        return new(curve, IccXyzTag.Read(colorant));
    }

    /// <summary>Finds a tag required by the matrix or grayscale model.</summary>
    /// <param name="profile">The validated profile.</param>
    /// <param name="signature">The tag signature.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The nonempty element.</returns>
    /// <exception cref="NotSupportedException">The selected transform requires a tag that the profile does not contain.</exception>
    private static ReadOnlySpan<byte> GetRequiredTag(IccProfile profile, uint signature, CancellationToken cancellationToken)
    {
        var data = profile.GetTag(signature, cancellationToken);
        return !data.IsEmpty ? data : throw new NotSupportedException("The ICC profile does not provide the required matrix or grayscale tags.");
    }
}
