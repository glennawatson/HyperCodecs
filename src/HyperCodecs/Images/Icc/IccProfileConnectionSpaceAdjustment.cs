// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>A black-point mapping in ICC D50 XYZ. The default value leaves colours unchanged.</summary>
[DebuggerDisplay("Scale={_scale}, Fixed D50 white={_preserveWhite}")]
public readonly record struct IccProfileConnectionSpaceAdjustment
{
    /// <summary>The ICC media white point tag signature.</summary>
    private const uint MediaWhiteTag = 0x77747074;

    /// <summary>The per-component scale, with zero Y reserved for the default identity.</summary>
    private readonly IccXyz _scale;

    /// <summary>Whether to scale the distance from D50 white rather than from zero.</summary>
    private readonly bool _preserveWhite;

    /// <summary>Initializes a new instance of the <see cref="IccProfileConnectionSpaceAdjustment"/> struct.</summary>
    /// <param name="scale">The three positive channel scales.</param>
    /// <param name="preserveWhite">Whether D50 white stays fixed under the mapping.</param>
    private IccProfileConnectionSpaceAdjustment(IccXyz scale, bool preserveWhite)
    {
        _scale = scale;
        _preserveWhite = preserveWhite;
    }

    /// <summary>Gets whether the relative XYZ colour is unchanged.</summary>
    internal bool IsIdentity => _scale.Y <= 0;

    /// <summary>Creates the profile connection space mapping for known black luminances without estimating them from profiles.</summary>
    /// <param name="sourceLuminance">The source black's media-relative Y, at least zero and less than one.</param>
    /// <param name="destinationLuminance">The destination black's media-relative Y, at least zero and less than one.</param>
    /// <returns>A mapping that keeps D50 white fixed and maps neutral source black to destination black.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A black luminance is nonfinite or outside the supported range.</exception>
    public static IccProfileConnectionSpaceAdjustment BlackPointCompensation(double sourceLuminance, double destinationLuminance)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sourceLuminance, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sourceLuminance, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(destinationLuminance, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(destinationLuminance, 1);

        // ICC White Paper 40, section 5; ISO 18619 uses this mapping after determining both black points.
        var scale = (1 - destinationLuminance) / (1 - sourceLuminance);
        return scale switch
        {
            1 => default,
            _ => new(new(scale, scale, scale), preserveWhite: true),
        };
    }

    /// <summary>Estimates source black, then maps it to a known destination black luminance.</summary>
    /// <param name="source">The ICC Gray, red-green-blue, Lab or cyan-magenta-yellow-black source profile.</param>
    /// <param name="intent">The rendering intent. Absolute colorimetry disables compensation.</param>
    /// <param name="destinationLuminance">The destination black's media-relative Y, such as zero for ideal sRGB.</param>
    /// <param name="cancellationToken">Cancels parsing or evaluation.</param>
    /// <returns>The mapping that preserves D50 white.</returns>
    /// <exception cref="NotSupportedException">The source profile's encoding or required transforms are unsupported.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The intent or destination luminance is invalid.</exception>
    public static IccProfileConnectionSpaceAdjustment BlackPointCompensation(IccProfile source, IccLookupIntent intent, double destinationLuminance, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)intent, (uint)IccLookupIntent.AbsoluteColorimetric);
        return intent == IccLookupIntent.AbsoluteColorimetric
            ? default
            : BlackPointCompensation(IccBlackPoint.Source(source, intent, cancellationToken), destinationLuminance);
    }

    /// <summary>Applies a profile connection space black-point mapping without clipping the colour to the output gamut.</summary>
    /// <param name="color">A colour in ICC D50 XYZ.</param>
    /// <returns>The adjusted colour.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IccXyz Apply(IccXyz color)
    {
        var scale = _scale;
        if (scale.Y <= 0)
        {
            return color;
        }

        // Measuring the distance from white keeps it fixed even for very large black-point scales.
        return _preserveWhite
            ? new(
                IccLookupProfileConnectionSpace.WhiteX + ((color.X - IccLookupProfileConnectionSpace.WhiteX) * scale.X),
                1 + ((color.Y - 1) * scale.Y),
                IccLookupProfileConnectionSpace.WhiteZ + ((color.Z - IccLookupProfileConnectionSpace.WhiteZ) * scale.Z))
            : new(color.X * scale.X, color.Y * scale.Y, color.Z * scale.Z);
    }

    /// <summary>Resolves the adjustment for an ICC source profile and a D50 destination.</summary>
    /// <param name="profile">The source profile.</param>
    /// <param name="intent">The requested rendering intent.</param>
    /// <param name="compensation">The optional mapping for the non-absolute intents.</param>
    /// <param name="token">Cancels lookup of the source white point.</param>
    /// <returns>The adjustment to apply after evaluating the device-to-profile connection space stages.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IccProfileConnectionSpaceAdjustment Resolve(IccProfile profile, IccLookupIntent intent, scoped in IccProfileConnectionSpaceAdjustment compensation, CancellationToken token) =>
        intent == IccLookupIntent.AbsoluteColorimetric ? ReadAbsolute(profile, inverse: false, token) : compensation;

    /// <summary>Reverses the media-relative normalization in ICC.1 Annex D.6, equation D.7.</summary>
    /// <param name="profile">The source profile supplying the D50-adapted media white.</param>
    /// <param name="inverse">Whether to scale absolute XYZ back to media-relative XYZ for a destination profile.</param>
    /// <param name="token">Cancels tag reading.</param>
    /// <returns>The absolute-colorimetric adjustment.</returns>
    /// <exception cref="InvalidDataException">The profile does not supply a valid media white point.</exception>
    internal static IccProfileConnectionSpaceAdjustment ReadAbsolute(IccProfile profile, bool inverse, CancellationToken token)
    {
        var white = IccXyzTag.Read(profile.GetTag(MediaWhiteTag, token));
        if (white.X <= 0 || white.Y <= 0 || white.Z <= 0)
        {
            throw new InvalidDataException("The ICC media white components must be positive.");
        }

        var scale = inverse
            ? new IccXyz(IccLookupProfileConnectionSpace.WhiteX / white.X, 1 / white.Y, IccLookupProfileConnectionSpace.WhiteZ / white.Z)
            : new(white.X / IccLookupProfileConnectionSpace.WhiteX, white.Y, white.Z / IccLookupProfileConnectionSpace.WhiteZ);
        return new(scale, preserveWhite: false);
    }
}
