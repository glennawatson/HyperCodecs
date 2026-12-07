// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Resolves the JPX colour and opacity declarations representable in one RGBA raster.</summary>
internal static class Jpeg2000JpxColor
{
    /// <summary>Maps the selected device colours and image-wide opacity to their logical channels.</summary>
    /// <param name="metadata">The single layer's resolved presentation.</param>
    /// <param name="space">The selected enumerated colour space, or Automatic for ICC.</param>
    /// <param name="deviceChannels">The destination indexed by device colour order.</param>
    /// <param name="token">Cancels reading colour and channel boxes.</param>
    /// <returns>The RGBA channel routing before reconstruction.</returns>
    /// <exception cref="InvalidDataException">The channel layout does not match the selected colour space.</exception>
    /// <exception cref="NotSupportedException">The presentation requires an unsupported colour or opacity operation.</exception>
    internal static Jp2Channels Read(scoped in Jpeg2000FileMetadata metadata, Jpeg2000ColorSpace space, Span<byte> deviceChannels, CancellationToken token)
    {
        if (metadata.Registration is { IsIdentity: false } || metadata.ChromaKeyValues != 0)
        {
            throw new NotSupportedException("Use native component rows to apply JPX layer registration or chroma-key opacity.");
        }

        if (metadata.Components > Jpeg2000Header.MaxNativeComponents || metadata.Channels > byte.MaxValue)
        {
            throw new NotSupportedException("The JPX component or channel count is not supported for RGBA decoding.");
        }

        if (space is Jpeg2000ColorSpace.Grayscale or Jpeg2000ColorSpace.Srgb)
        {
            CheckDirectRegistration(in metadata, token);
        }

        var channels = metadata.ChannelDefinitions == 0
            ? ReadImplicit(metadata.Channels, metadata.ImplicitOpacity, deviceChannels)
            : Jp2ChannelDefinition.ReadMapping(metadata.ChannelDefinitionPayload, metadata.Channels, deviceChannels, token);
        return channels with { Components = metadata.Components, ColorSpace = space };
    }

    /// <summary>Chooses the highest signed precedence among supported alternatives (T.801 M.11.7.3).</summary>
    /// <param name="specifications">The validated colour space declarations in file order.</param>
    /// <param name="token">Cancels validation of embedded profiles.</param>
    /// <param name="matrix">The chosen matrix or grayscale ICC transform, if any.</param>
    /// <param name="lookup">The chosen device lookup, if any.</param>
    /// <returns>The selected colour space.</returns>
    /// <exception cref="NotSupportedException">No declaration can be rendered to RGBA.</exception>
    internal static Jpeg2000ColorSpecification Select(
        Jpeg2000ColorSpecifications specifications,
        CancellationToken token,
        out IccMatrixTransform matrix,
        out IccLookupTransform lookup)
    {
        Jpeg2000ColorSpecification best = default;
        var precedence = int.MinValue;
        matrix = default;
        lookup = default;
        foreach (var specification in specifications)
        {
            if (specification.Precedence <= precedence || !TryColor(specification, token, out var candidateMatrix, out var candidateLookup))
            {
                continue;
            }

            best = specification;
            precedence = specification.Precedence;
            matrix = candidateMatrix;
            lookup = candidateLookup;
        }

        return best.Method != Jpeg2000ColorMethod.None
            ? best
            : throw new NotSupportedException("The JPX layer has no supported colour declaration for RGBA decoding.");
    }

    /// <summary>Checks whether this colour method can be rendered, preserving malformed-profile errors.</summary>
    /// <param name="specification">The candidate colour declaration.</param>
    /// <param name="token">Cancels profile validation.</param>
    /// <param name="matrix">The supported matrix or grayscale transform.</param>
    /// <param name="lookup">The supported ICC device lookup.</param>
    /// <returns>Whether the candidate describes a supported display transform.</returns>
    private static bool TryColor(Jpeg2000ColorSpecification specification, CancellationToken token, out IccMatrixTransform matrix, out IccLookupTransform lookup)
    {
        matrix = default;
        lookup = default;
        try
        {
            switch (specification.Method)
            {
                case Jpeg2000ColorMethod.Enumerated:
                {
                    return (Jpeg2000ColorSpace)specification.EnumeratedColorSpace is Jpeg2000ColorSpace.Grayscale or Jpeg2000ColorSpace.Srgb
                        or Jpeg2000ColorSpace.Sycc or Jpeg2000ColorSpace.ExtendedSycc or Jpeg2000ColorSpace.CieLab
                        or Jpeg2000ColorSpace.ExtendedSrgb or Jpeg2000ColorSpace.RommRgb;
                }

                case Jpeg2000ColorMethod.RestrictedIcc:
                {
                    matrix = Jp2ColorSpecification.ReadProfile(specification.IccProfile, token);
                    return true;
                }

                case Jpeg2000ColorMethod.AnyIcc:
                {
                    var profile = IccProfile.Read(specification.IccProfile, token);
                    lookup = IccLookupTransform.ReadIfSupported(profile, IccLookupIntent.RelativeColorimetric, default, token);
                    if (lookup.ChannelCount == 0)
                    {
                        matrix = IccMatrixTransform.Read(profile, token);
                    }

                    return true;
                }

                default:
                {
                    return false;
                }
            }
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Rejects fractional component offsets that the direct tile renderer cannot apply.</summary>
    /// <param name="metadata">The resolved JPX presentation and its bounded codestream.</param>
    /// <param name="token">Cancels reading the main header.</param>
    /// <exception cref="NotSupportedException">A component is offset from its sample grid.</exception>
    private static void CheckDirectRegistration(scoped in Jpeg2000FileMetadata metadata, CancellationToken token)
    {
        Span<Jpeg2000ComponentRegistration> registrations = stackalloc Jpeg2000ComponentRegistration[Jpeg2000Header.MaxNativeComponents];
        if (metadata.CopyComponentRegistrations(registrations, token) && registrations[..metadata.Components].ContainsAnyExcept(default(Jpeg2000ComponentRegistration)))
        {
            throw new NotSupportedException("Use native component rows to register direct JPX colour components.");
        }
    }

    /// <summary>Places the optional OPCT alpha channel after the ordered colour channels.</summary>
    /// <param name="channels">The number of logical channels after component mapping.</param>
    /// <param name="opacity">The declared image-wide opacity mode.</param>
    /// <param name="deviceChannels">The device channel indices in COLR order.</param>
    /// <returns>The default channel routing.</returns>
    /// <exception cref="InvalidDataException">The implicit routing does not describe every colour and opacity channel.</exception>
    private static Jp2Channels ReadImplicit(int channels, Jpeg2000AlphaAssociation opacity, Span<byte> deviceChannels)
    {
        var hasOpacity = opacity != Jpeg2000AlphaAssociation.None;
        if (channels != deviceChannels.Length + (hasOpacity ? 1 : 0))
        {
            throw new InvalidDataException("The JPX colour and opacity declarations do not match the logical channel count.");
        }

        for (var channel = 0; channel < deviceChannels.Length; channel++)
        {
            deviceChannels[channel] = (byte)channel;
        }

        return Jp2Channels.Opaque(deviceChannels.Length) with { Opacity = hasOpacity ? (byte)channels : (byte)0, Premultiplied = opacity == Jpeg2000AlphaAssociation.Premultiplied };
    }
}
