// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Applies a device-to-connection-space lookup while borrowing its profile bytes.</summary>
[DebuggerDisplay("{ChannelCount} device channels")]
public readonly ref struct IccLookupTransform
{
    /// <summary>The validated lookup stages.</summary>
    private readonly IccLegacyLookupPipeline _pipeline;

    /// <summary>The validated multi-stage AToB lookup, when present.</summary>
    private readonly IccLookupTableStages _deviceToProfileConnectionSpace;

    /// <summary>Whether the output codes represent Lab rather than XYZ.</summary>
    private readonly bool _lab;

    /// <summary>The post-lookup XYZ mapping for the chosen rendering intent.</summary>
    private readonly IccProfileConnectionSpaceAdjustment _adjustment;

    /// <summary>Initializes a new instance of the <see cref="IccLookupTransform"/> struct.</summary>
    /// <param name="pipeline">The validated stages borrowing the profile data.</param>
    /// <param name="lab">Whether to read Lab output codes.</param>
    /// <param name="adjustment">The mapping to apply in D50 XYZ.</param>
    private IccLookupTransform(IccLegacyLookupPipeline pipeline, bool lab, scoped in IccProfileConnectionSpaceAdjustment adjustment)
    {
        _pipeline = pipeline;
        _lab = lab;
        _adjustment = adjustment;
    }

    /// <summary>Initializes a new instance of the <see cref="IccLookupTransform"/> struct for a multi-stage transform.</summary>
    /// <param name="pipeline">The validated AToB stages borrowing the profile data.</param>
    /// <param name="lab">Whether to read Lab output codes.</param>
    /// <param name="adjustment">The mapping to apply in D50 XYZ.</param>
    private IccLookupTransform(IccLookupTableStages pipeline, bool lab, scoped in IccProfileConnectionSpaceAdjustment adjustment)
    {
        _deviceToProfileConnectionSpace = pipeline;
        _lab = lab;
        _adjustment = adjustment;
    }

    /// <summary>Gets the number of device channels per pixel, or zero for an uninitialized transform.</summary>
    public int ChannelCount => _deviceToProfileConnectionSpace.Channels != 0 ? _deviceToProfileConnectionSpace.Channels : _pipeline.Shape.Channels;

    /// <summary>Reads a device lookup using media-relative colorimetry, falling back to A2B0.</summary>
    /// <param name="profile">The profile supplying the lookup stages.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The transform, borrowing its tables from the profile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IccLookupTransform Read(IccProfile profile, CancellationToken cancellationToken) => Read(profile, IccLookupIntent.RelativeColorimetric, cancellationToken);

    /// <summary>Reads an ICC.1 lut8Type, lut16Type, or lutAToBType transform for the requested rendering intent.</summary>
    /// <param name="profile">The profile supplying the lookup stages.</param>
    /// <param name="intent">The input lookup tag to select.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The transform, borrowing its tables from the profile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IccLookupTransform Read(IccProfile profile, IccLookupIntent intent, CancellationToken cancellationToken) =>
        Read(profile, intent, default, cancellationToken);

    /// <summary>Reads a device lookup with a caller-supplied black-point mapping.</summary>
    /// <param name="profile">The profile supplying the lookup stages.</param>
    /// <param name="intent">The rendering intent used to select the lookup and post-processing.</param>
    /// <param name="compensation">An optional black-point mapping, ignored for absolute colorimetry.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The transform, borrowing its tables from the profile.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The intent is not defined.</exception>
    /// <exception cref="NotSupportedException">The profile does not provide a supported device-to-profile connection space lookup.</exception>
    public static IccLookupTransform Read(IccProfile profile, IccLookupIntent intent, scoped in IccProfileConnectionSpaceAdjustment compensation, CancellationToken cancellationToken)
    {
        var transform = ReadIfSupported(profile, intent, compensation, cancellationToken);
        return transform.ChannelCount != 0
            ? transform
            : throw new NotSupportedException("The ICC profile does not provide a supported device lookup for this intent.");
    }

    /// <summary>Converts one colour to D50 PCSXYZ without clipping it to a display gamut.</summary>
    /// <param name="components">One device pixel in profile channel order. Values are clipped to zero through one.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>The converted D50 colour.</returns>
    public IccXyz ToXyz(ReadOnlySpan<float> components, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNotEqual(components.Length, RequireChannels(), nameof(components));
        var color = _deviceToProfileConnectionSpace.Channels != 0 ? IccAToBLookup.ToXyz(_deviceToProfileConnectionSpace, components, _lab, cancellationToken) : Evaluate(components);
        return _adjustment.Apply(color);
    }

    /// <summary>Transforms packed 8-bit device pixels to sRGB, with no alpha or padding.</summary>
    /// <param name="source">Device pixels in profile channel order.</param>
    /// <param name="destination">Three bytes per source pixel, without overlapping the source. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels conversion. An output prefix may already be written.</param>
    /// <exception cref="ArgumentException">The source ends with a partial device pixel.</exception>
    [SkipLocalsInit]
    public void TransformToRedGreenBlue(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var channels = RequireChannels();
        var pixels = Math.DivRem(source.Length, channels, out var tail);
        if (tail != 0)
        {
            throw new ArgumentException("The source contains a partial ICC device pixel.", nameof(source));
        }

        const int RedGreenBlue = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length / RedGreenBlue, pixels, nameof(destination));
        if (_deviceToProfileConnectionSpace.Channels != 0)
        {
            IccAToBLookup.WriteRedGreenBlue(_deviceToProfileConnectionSpace, source, destination, _lab, _adjustment, cancellationToken);
            return;
        }

        if (pixels >= IccLookupColorLookupTable.MinimumPreparedPixels && channels <= IccLookupColorLookupTable.MaximumPreparedChannels && !_pipeline.Shape.XyzInput)
        {
            WritePreparedRow(source, destination, channels, cancellationToken);
            return;
        }

        Span<float> scratch = stackalloc float[IccLookupColorLookupTable.MaximumChannels];
        var values = scratch[..channels];
        for (var index = 0; index < pixels; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IccLookupColorLookupTable.LoadBytes(source.Slice(index * channels, channels), values);
            IccSrgb.WriteRedGreenBlue(_adjustment.Apply(Evaluate(values)), destination.Slice(index * RedGreenBlue, RedGreenBlue));
        }
    }

    /// <summary>Converts packed device samples to straight BGRA8 without expanding or quantizing the input row.</summary>
    /// <param name="row">The high-bit-first device samples, normalized decode endpoints and straight opacity.</param>
    /// <param name="destination">Four bytes per pixel, with no overlap with the inputs. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels conversion. A destination prefix may already be written.</param>
    /// <exception cref="InvalidOperationException">The transform is not initialized.</exception>
    /// <exception cref="ArgumentException">The packed row or output does not match the device layout.</exception>
    public void TransformToBlueGreenRedAlpha(scoped IccPackedRow row, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = RequireChannels();
        IccBlueGreenRedAlphaRows.FromLookup(row, destination, _deviceToProfileConnectionSpace, _pipeline, _lab, _adjustment, cancellationToken);
    }

    /// <summary>
    /// Evaluates this transform once at every table node into a reusable sRGB grid, so later 8-bit rows only interpolate.
    /// Prepare once per profile and keep the result for many rows; preparing costs about as much as converting a few thousand pixels.
    /// </summary>
    /// <param name="cancellationToken">Cancels preparation.</param>
    /// <returns>The prepared transform, which the caller disposes, or null when the lookup has no grid with four or fewer channels, or its grid is too large.</returns>
    /// <exception cref="InvalidOperationException">The transform is not initialized.</exception>
    public IccPreparedLookup? Prepare(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = RequireChannels();
        return IccPreparedLookupBuilder.TryCreate(_deviceToProfileConnectionSpace, _pipeline, _lab, _adjustment, cancellationToken);
    }

    /// <summary>Reads a supported lookup or returns an empty transform if the profile needs a different colour model.</summary>
    /// <param name="profile">The validated profile.</param>
    /// <param name="intent">The rendering intent used to select the lookup.</param>
    /// <param name="compensation">An optional black-point mapping.</param>
    /// <param name="cancellationToken">Cancels parsing the transform.</param>
    /// <returns>The transform borrowing the profile's lookup tables, or an empty transform.</returns>
    internal static IccLookupTransform ReadIfSupported(IccProfile profile, IccLookupIntent intent, scoped in IccProfileConnectionSpaceAdjustment compensation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)intent, (uint)IccLookupIntent.AbsoluteColorimetric);
        var header = profile.Header;
        var channels = IccDeviceSpace.Count(header.ColorSpace);
        if (channels == 0 || header.ProfileConnectionSpace is not (IccLookupProfileConnectionSpace.Xyz or IccLookupProfileConnectionSpace.Lab))
        {
            return default;
        }

        var tag = IccRenderingTags.Find(profile, intent, IccRenderingTags.PerceptualInput, cancellationToken);
        if (!tag.StartsWith("mAB "u8) && !tag.StartsWith("mft1"u8) && !tag.StartsWith("mft2"u8))
        {
            return default;
        }

        var lab = header.ProfileConnectionSpace == IccLookupProfileConnectionSpace.Lab;
        var adjustment = IccProfileConnectionSpaceAdjustment.Resolve(profile, intent, compensation, cancellationToken);
        return tag.StartsWith("mAB "u8)
            ? new(IccLookupTableStageReader.Read(tag, channels, reverse: false, cancellationToken), lab, adjustment)
            : new(IccLegacyLookup.Read(tag, channels, header.ColorSpace == IccLookupProfileConnectionSpace.Xyz), lab, adjustment);
    }

    /// <summary>Runs the tabular pipeline and decodes its connection-space values.</summary>
    /// <param name="values">The normalized device values.</param>
    /// <returns>The D50 colour outside or inside the display gamut.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private IccXyz Evaluate(ReadOnlySpan<float> values) => IccLookupProfileConnectionSpace.Decode(IccLegacyLookup.Evaluate(_pipeline, values), _lab, _pipeline.Shape.Bytes != 1);

    /// <summary>Converts a byte row without evaluating its input curves or finding grid coordinates per pixel.</summary>
    /// <param name="source">The interleaved device pixels.</param>
    /// <param name="destination">The interleaved sRGB output.</param>
    /// <param name="channels">The number of device channels.</param>
    /// <param name="token">Cancels conversion. The destination prefix may already be filled.</param>
    [SkipLocalsInit]
    private void WritePreparedRow(ReadOnlySpan<byte> source, Span<byte> destination, int channels, CancellationToken token)
    {
        const int RedGreenBlue = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;
        Span<IccLookupByteCell> all = stackalloc IccLookupByteCell[IccLookupColorLookupTable.MaximumPreparedChannels * IccLookupColorLookupTable.ByteDomain];
        Span<IccLookupAxis> scratch = stackalloc IccLookupAxis[IccLookupColorLookupTable.MaximumPreparedChannels];
        var axes = scratch[..channels];
        var table = all[..(channels * IccLookupColorLookupTable.ByteDomain)];
        IccLegacyLookup.PrepareByteTable(_pipeline, table, token);
        var wide = _pipeline.Shape.Bytes != 1;
        var colorLookupTable = _pipeline.ColorLookupTable;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var color = IccLookupColorLookupTable.SampleBytes(colorLookupTable, source, table, axes);
            var profileConnectionSpace = IccLegacyLookup.ReadOutput(_pipeline, color);
            IccSrgb.WriteRedGreenBlue(_adjustment.Apply(IccLookupProfileConnectionSpace.Decode(profileConnectionSpace, _lab, wide)), destination[..RedGreenBlue]);
            source = source[channels..];
            destination = destination[RedGreenBlue..];
        }
    }

    /// <summary>Checks that the transform has a usable device layout.</summary>
    /// <returns>The channel count in the validated pipeline.</returns>
    /// <exception cref="InvalidOperationException">The transform is not initialized.</exception>
    private int RequireChannels() => ChannelCount != 0 ? ChannelCount : throw new InvalidOperationException("The ICC lookup transform is not initialized.");
}
