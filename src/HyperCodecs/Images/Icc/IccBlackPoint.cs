// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Estimates source black from the directional lookups and endpoint candidates in ISO 18619 §4.2.</summary>
internal static class IccBlackPoint
{
    /// <summary>The luminance of L* = 50, the ISO 18619 source black limit.</summary>
    private const double MaximumY = HalfLightnessRoot * HalfLightnessRoot * HalfLightnessRoot;

    /// <summary>The Lab intermediate coordinate corresponding to L* = 50.</summary>
    private const double HalfLightnessRoot = (50.0 + 16.0) / 116.0;

    /// <summary>Estimates the neutral source black luminance for one ICC rendering intent.</summary>
    /// <param name="profile">The source profile supplying device-to-PCS data.</param>
    /// <param name="intent">A non-absolute rendering intent.</param>
    /// <param name="token">Cancels parsing or evaluation.</param>
    /// <returns>The Y component of the source black point in the D50 connection space.</returns>
    /// <exception cref="NotSupportedException">The profile uses a device encoding without documented black-point candidates.</exception>
    internal static double Source(IccProfile profile, IccLookupIntent intent, CancellationToken token)
    {
        var colorSpace = profile.Header.ColorSpace;
        if (colorSpace is not (IccDeviceSpace.Gray or IccDeviceSpace.Rgb or IccDeviceSpace.Cmyk or IccLookupPcs.Lab))
        {
            throw new NotSupportedException("ICC source black estimation requires a Gray, RGB, CMYK, or Lab device space.");
        }

        var tag = IccRenderingTags.Find(profile, intent, IccRenderingTags.PerceptualInput, token);
        var darkest = tag.IsEmpty
            ? EstimateMatrix(IccMatrixTransform.Read(profile, intent, token), token)
            : EstimateLookup(profile, intent, colorSpace, tag.StartsWith("mft2"u8), token);

        // L* is monotone in Y. Searching and applying its cap in XYZ avoids an unnecessary Lab round trip.
        return Math.Clamp(darkest, 0, MaximumY);
    }

    /// <summary>Checks the black and white device endpoints, including inverse polarity curves.</summary>
    /// <param name="transform">The validated grayscale or RGB matrix transform.</param>
    /// <param name="token">Cancels colour conversion.</param>
    /// <returns>The Y coordinate of the darker endpoint.</returns>
    [SkipLocalsInit]
    private static double EstimateMatrix(scoped IccMatrixTransform transform, CancellationToken token)
    {
        const int Rgb = IccLookupClut.PcsChannels;
        const int Endpoints = 2;
        var channels = transform.ChannelCount;
        Span<byte> data = stackalloc byte[Rgb * Endpoints];
        data[..channels].Clear();
        data.Slice(channels, channels).Fill(byte.MaxValue);
        Span<IccXyz> output = stackalloc IccXyz[Endpoints];
        transform.Transform(data[..(channels * Endpoints)], output, token);
        return Math.Min(output[0].Y, output[1].Y);
    }

    /// <summary>Evaluates the appropriate device endpoints or the printer's perceptual black recipe.</summary>
    /// <param name="profile">The source profile.</param>
    /// <param name="intent">The intent used to map the given device point to PCS.</param>
    /// <param name="space">The profile's device colour space signature.</param>
    /// <param name="legacyLab">Whether a Lab device input uses legacy lut16Type codes.</param>
    /// <param name="token">Cancels profile evaluation.</param>
    /// <returns>The resulting black luminance.</returns>
    [SkipLocalsInit]
    private static double EstimateLookup(IccProfile profile, IccLookupIntent intent, uint space, bool legacyLab, CancellationToken token)
    {
        var input = IccLookupTransform.Read(profile, intent, token);
        Span<float> storage = stackalloc float[IccDeviceSpace.InkChannels];
        var values = storage[..input.ChannelCount];
        if (space == IccLookupPcs.Lab)
        {
            var black = IccLookupPcs.Encode(default, lab: true, byteXyz: false, legacyLab);
            black.CopyTo(storage);
            return input.ToXyz(values, token).Y;
        }

        if (space == IccDeviceSpace.Cmyk && !profile.GetTag(IccRenderingTags.PerceptualOutput, token).IsEmpty)
        {
            IccOutputLookup.Read(profile, IccLookupIntent.Perceptual, token).FromXyz(default, values, token);
            return input.ToXyz(values, token).Y;
        }

        return EvaluateCorners(input, values, space == IccDeviceSpace.Cmyk, token);
    }

    /// <summary>Chooses the darkest specified device vertex, without assuming normal polarity.</summary>
    /// <param name="input">The selected lookup into the connection space.</param>
    /// <param name="values">Scratch for a device coordinate.</param>
    /// <param name="cmyk">Whether to include black-only and CMY-only vertices.</param>
    /// <param name="token">Cancels evaluation.</param>
    /// <returns>The darkest Y coordinate.</returns>
    private static double EvaluateCorners(scoped IccLookupTransform input, Span<float> values, bool cmyk, CancellationToken token)
    {
        values.Fill(1);
        var darker = input.ToXyz(values, token).Y;
        if (cmyk)
        {
            values[^1] = 0;
            darker = Math.Min(darker, input.ToXyz(values, token).Y);
        }

        values.Clear();
        darker = Math.Min(darker, input.ToXyz(values, token).Y);
        if (cmyk)
        {
            values[^1] = 1;
            darker = Math.Min(darker, input.ToXyz(values, token).Y);
        }

        return darker;
    }
}
