// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Applies legacy or ICC.1 §10.13 transformations from the profile connection space into device channels.</summary>
internal static class IccBToALookup
{
    /// <summary>The number of profile connection space components and the size of the B and M curve sets.</summary>
    private const int ProfileConnectionSpace = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;

    /// <summary>Converts one or more colours using optional matrix, M, colour lookup table and A stages.</summary>
    /// <param name="stages">The validated reverse multi-stage lookup.</param>
    /// <param name="source">The D50 connection-space colours.</param>
    /// <param name="device">Receives all normalized device colours.</param>
    /// <param name="lab">Whether the lookup uses Lab profile connection space codes.</param>
    /// <param name="adjustment">Scales absolute colour to media-relative colour for the reverse lookup.</param>
    /// <param name="token">Cancels evaluation.</param>
    [SkipLocalsInit]
    internal static void Convert(
        scoped in IccLookupTableStages stages,
        ReadOnlySpan<IccXyz> source,
        Span<float> device,
        bool lab,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        CancellationToken token)
    {
        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLookupTableStageReader.MaximumCurves];
        IccLookupTableStageReader.Prepare(stages, curves, token);
        var channels = stages.Channels;
        var tag = stages.Tag;
        var offsets = stages.Offsets;
        foreach (var xyz in source)
        {
            token.ThrowIfCancellationRequested();
            var profileConnectionSpace = IccLookupProfileConnectionSpace.Encode(adjustment.Apply(xyz), lab, byteXyz: false, legacyLab: false);
            var color = IccLookupTableStageMath.ApplyCurves(tag, curves[..ProfileConnectionSpace], profileConnectionSpace);
            if (offsets.Matrix != 0)
            {
                color = IccLookupTableStageMath.ApplyCurves(tag, curves.Slice(ProfileConnectionSpace, ProfileConnectionSpace), IccLookupTableStageMath.ApplyMatrix(stages, color));
            }

            var output = device[..channels];
            if (offsets.Grid == 0)
            {
                output[0] = color.GetElement(0);
                output[1] = color.GetElement(1);
                output[ProfileConnectionSpace - 1] = color.GetElement(ProfileConnectionSpace - 1);
            }
            else
            {
                IccLookupColorLookupTable.SampleDevice(stages.Grid, color, output);
                ApplyDeviceCurves(tag, curves[(ProfileConnectionSpace + ProfileConnectionSpace)..], output);
            }

            device = device[channels..];
        }
    }

    /// <summary>Converts colours through a legacy lookup table with normalized profile connection space input and arbitrary device output.</summary>
    /// <param name="pipeline">The validated legacy reverse lookup.</param>
    /// <param name="source">The D50 connection-space colours.</param>
    /// <param name="device">Receives the normalized device colours.</param>
    /// <param name="channels">The number of device components per output pixel.</param>
    /// <param name="lab">Whether the lookup uses Lab profile connection space codes.</param>
    /// <param name="adjustment">Scales absolute colour to media-relative colour for the reverse lookup.</param>
    /// <param name="token">Cancels evaluation.</param>
    [SkipLocalsInit]
    internal static void ConvertLegacy(
        scoped in IccLegacyLookupPipeline pipeline,
        ReadOnlySpan<IccXyz> source,
        Span<float> device,
        int channels,
        bool lab,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        CancellationToken token)
    {
        var wide = pipeline.Shape.Bytes != 1;
        Span<float> encoded = stackalloc float[ProfileConnectionSpace + 1];
        Span<float> coordinates = stackalloc float[ProfileConnectionSpace];
        foreach (var xyz in source)
        {
            token.ThrowIfCancellationRequested();
            IccLookupProfileConnectionSpace.Encode(adjustment.Apply(xyz), lab, byteXyz: !wide, legacyLab: wide).CopyTo(encoded);
            IccLegacyLookup.ReadInput(pipeline, encoded[..ProfileConnectionSpace], coordinates);
            var output = device[..channels];
            IccLookupColorLookupTable.SampleDevice(pipeline.ColorLookupTable, Vector128.Create(coordinates[0], coordinates[1], coordinates[ProfileConnectionSpace - 1], 0), output);
            IccLegacyLookup.ReadOutput(pipeline, output);
            device = device[channels..];
        }
    }

    /// <summary>Applies the A curves in device channel order after colour lookup table interpolation.</summary>
    /// <param name="tag">The element supplying sampled curve data.</param>
    /// <param name="curves">One A curve per output channel.</param>
    /// <param name="device">The interpolated codes to replace with tone responses.</param>
    private static void ApplyDeviceCurves(ReadOnlySpan<byte> tag, ReadOnlySpan<IccCurveDefinition> curves, Span<float> device)
    {
        for (var index = 0; index < device.Length; index++)
        {
            device[index] = curves[index].Evaluate(tag, IccLookupColorLookupTable.Unit(device[index]));
        }
    }
}
