// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Converts D50 XYZ into normalized device colours using a profile's BToA lookup.</summary>
[DebuggerDisplay("{ChannelCount} device channels")]
public readonly ref struct IccOutputLookup
{
    /// <summary>The validated legacy lookup when present.</summary>
    private readonly IccLegacyLookupPipeline _legacy;

    /// <summary>The validated multi-stage lookup when present.</summary>
    private readonly IccLookupTableStages _modern;

    /// <summary>The conversion of absolute XYZ to the destination medium's relative XYZ.</summary>
    private readonly IccProfileConnectionSpaceAdjustment _adjustment;

    /// <summary>Whether the connection-space encoding is Lab.</summary>
    private readonly bool _lab;

    /// <summary>Initializes a new instance of the <see cref="IccOutputLookup"/> struct.</summary>
    /// <param name="legacy">The legacy lookup, if selected.</param>
    /// <param name="modern">The multi-stage lookup, if selected.</param>
    /// <param name="channels">The number of device output channels.</param>
    /// <param name="lab">Whether the connection space is Lab.</param>
    /// <param name="adjustment">The connection-space scaling.</param>
    private IccOutputLookup(IccLegacyLookupPipeline legacy, IccLookupTableStages modern, int channels, bool lab, scoped in IccProfileConnectionSpaceAdjustment adjustment)
    {
        _legacy = legacy;
        _modern = modern;
        _adjustment = adjustment;
        _lab = lab;
        ChannelCount = channels;
    }

    /// <summary>Gets the number of device output channels, or zero for an uninitialized transform.</summary>
    public int ChannelCount { get; }

    /// <summary>Reads the profile's media-relative lookup, falling back to the perceptual tag.</summary>
    /// <param name="profile">The destination profile.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The output lookup, borrowing the profile's bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IccOutputLookup Read(IccProfile profile, CancellationToken cancellationToken) =>
        Read(profile, IccLookupIntent.RelativeColorimetric, cancellationToken);

    /// <summary>Reads a lut8Type, lut16Type, or lutBToAType tag for the specified rendering intent.</summary>
    /// <param name="profile">The destination profile.</param>
    /// <param name="intent">The rendering intent. Absolute XYZ input is scaled to the destination's media white.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The output lookup, borrowing the profile's bytes.</returns>
    /// <exception cref="NotSupportedException">No compatible profile connection space lookup is present.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The rendering intent is invalid.</exception>
    public static IccOutputLookup Read(IccProfile profile, IccLookupIntent intent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)intent, (uint)IccLookupIntent.AbsoluteColorimetric);
        var header = profile.Header;
        var channels = IccDeviceSpace.Count(header.ColorSpace);
        if (channels == 0 || header.ProfileConnectionSpace is not (IccLookupProfileConnectionSpace.Xyz or IccLookupProfileConnectionSpace.Lab))
        {
            throw new NotSupportedException("The ICC lookup requires a recognized device space and a Lab or XYZ connection space.");
        }

        var tag = IccRenderingTags.Find(profile, intent, IccRenderingTags.PerceptualOutput, cancellationToken);
        var modern = tag.StartsWith("mBA "u8);
        if (!modern && !tag.StartsWith("mft1"u8) && !tag.StartsWith("mft2"u8))
        {
            throw new NotSupportedException("The ICC profile does not provide a supported PCS-to-device lookup.");
        }

        var lab = header.ProfileConnectionSpace == IccLookupProfileConnectionSpace.Lab;
        var adjustment = intent == IccLookupIntent.AbsoluteColorimetric
            ? IccProfileConnectionSpaceAdjustment.ReadAbsolute(profile, inverse: true, cancellationToken)
            : default;
        return modern
            ? new(default, IccLookupTableStageReader.Read(tag, channels, reverse: true, cancellationToken), channels, lab, adjustment)
            : new(IccLegacyLookup.Read(tag, IccLookupColorLookupTable.ProfileConnectionSpaceChannels, channels, !lab), default, channels, lab, adjustment);
    }

    /// <summary>Converts one D50 XYZ colour into device channel order.</summary>
    /// <param name="source">The connection-space colour for the selected rendering intent.</param>
    /// <param name="destination">One normalized value per device channel. Extra entries are unchanged.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void FromXyz(IccXyz source, Span<float> destination, CancellationToken cancellationToken) =>
        TransformFromXyz(MemoryMarshal.CreateReadOnlySpan(ref source, 1), destination, cancellationToken);

    /// <summary>Converts a row of connection-space colours without expanding the profile tables.</summary>
    /// <param name="source">The D50 colours for the selected rendering intent.</param>
    /// <param name="destination">Interleaved normalized device channels. Extra entries are unchanged.</param>
    /// <param name="cancellationToken">Cancels conversion. A destination prefix may already be written.</param>
    /// <exception cref="InvalidOperationException">The transform is not initialized.</exception>
    /// <exception cref="ArgumentException">The source and output overlap.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The output is too short.</exception>
    public void TransformFromXyz(ReadOnlySpan<IccXyz> source, Span<float> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var channels = ChannelCount;
        if (channels == 0)
        {
            throw new InvalidOperationException("The ICC output lookup is not initialized.");
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(source.Length, destination.Length / channels, nameof(destination));
        if (MemoryMarshal.AsBytes(source).Overlaps(MemoryMarshal.AsBytes(destination[..(source.Length * channels)])))
        {
            throw new ArgumentException("ICC input and output spans cannot overlap.", nameof(destination));
        }

        if (source.IsEmpty)
        {
            return;
        }

        if (_modern.Channels != 0)
        {
            IccBToALookup.Convert(_modern, source, destination, _lab, _adjustment, cancellationToken);
        }
        else
        {
            IccBToALookup.ConvertLegacy(_legacy, source, destination, channels, _lab, _adjustment, cancellationToken);
        }
    }
}
