// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Applies legacy or ICC.1 §10.13 transformations from the PCS into device channels.</summary>
internal static class IccBToALookup
{
    /// <summary>The number of PCS components and the size of the B and M curve sets.</summary>
    private const int Pcs = IccLookupClut.PcsChannels;

    /// <summary>Converts one or more colours using optional matrix, M, CLUT and A stages.</summary>
    /// <param name="stages">The validated reverse multi-stage lookup.</param>
    /// <param name="source">The D50 connection-space colours.</param>
    /// <param name="device">Receives all normalized device colours.</param>
    /// <param name="lab">Whether the lookup uses Lab PCS codes.</param>
    /// <param name="adjustment">Scales absolute colour to media-relative colour for the reverse lookup.</param>
    /// <param name="token">Cancels evaluation.</param>
    [SkipLocalsInit]
    internal static void Convert(
        scoped in IccLutStages stages,
        ReadOnlySpan<IccXyz> source,
        Span<float> device,
        bool lab,
        scoped in IccPcsAdjustment adjustment,
        CancellationToken token)
    {
        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLutStageReader.MaxCurves];
        IccLutStageReader.Prepare(stages, curves, token);
        var channels = stages.Channels;
        var tag = stages.Tag;
        var offsets = stages.Offsets;
        foreach (var xyz in source)
        {
            token.ThrowIfCancellationRequested();
            var pcs = IccLookupPcs.Encode(adjustment.Apply(xyz), lab, byteXyz: false, legacyLab: false);
            var color = IccLutStageMath.ApplyCurves(tag, curves[..Pcs], pcs);
            if (offsets.Matrix != 0)
            {
                color = IccLutStageMath.ApplyCurves(tag, curves.Slice(Pcs, Pcs), IccLutStageMath.ApplyMatrix(stages, color));
            }

            var output = device[..channels];
            if (offsets.Grid == 0)
            {
                output[0] = color.GetElement(0);
                output[1] = color.GetElement(1);
                output[Pcs - 1] = color.GetElement(Pcs - 1);
            }
            else
            {
                IccLookupClut.SampleDevice(stages.Grid, color, output);
                ApplyDeviceCurves(tag, curves[(Pcs + Pcs)..], output);
            }

            device = device[channels..];
        }
    }

    /// <summary>Converts colours through a legacy LUT with normalized PCS input and arbitrary device output.</summary>
    /// <param name="pipeline">The validated legacy reverse lookup.</param>
    /// <param name="source">The D50 connection-space colours.</param>
    /// <param name="device">Receives the normalized device colours.</param>
    /// <param name="channels">The number of device components per output pixel.</param>
    /// <param name="lab">Whether the lookup uses Lab PCS codes.</param>
    /// <param name="adjustment">Scales absolute colour to media-relative colour for the reverse lookup.</param>
    /// <param name="token">Cancels evaluation.</param>
    [SkipLocalsInit]
    internal static void ConvertLegacy(
        scoped in IccLegacyLookupPipeline pipeline,
        ReadOnlySpan<IccXyz> source,
        Span<float> device,
        int channels,
        bool lab,
        scoped in IccPcsAdjustment adjustment,
        CancellationToken token)
    {
        var wide = pipeline.Shape.Bytes != 1;
        Span<float> encoded = stackalloc float[Pcs + 1];
        Span<float> coordinates = stackalloc float[Pcs];
        foreach (var xyz in source)
        {
            token.ThrowIfCancellationRequested();
            IccLookupPcs.Encode(adjustment.Apply(xyz), lab, byteXyz: !wide, legacyLab: wide).CopyTo(encoded);
            IccLegacyLookup.ReadInput(pipeline, encoded[..Pcs], coordinates);
            var output = device[..channels];
            IccLookupClut.SampleDevice(pipeline.Clut, Vector128.Create(coordinates[0], coordinates[1], coordinates[Pcs - 1], 0), output);
            IccLegacyLookup.ReadOutput(pipeline, output);
            device = device[channels..];
        }
    }

    /// <summary>Applies the A curves in device channel order after CLUT interpolation.</summary>
    /// <param name="tag">The element supplying sampled curve data.</param>
    /// <param name="curves">One A curve per output channel.</param>
    /// <param name="device">The interpolated codes to replace with tone responses.</param>
    private static void ApplyDeviceCurves(ReadOnlySpan<byte> tag, ReadOnlySpan<IccCurveDefinition> curves, Span<float> device)
    {
        for (var i = 0; i < device.Length; i++)
        {
            device[i] = curves[i].Evaluate(tag, IccLookupClut.Unit(device[i]));
        }
    }
}
