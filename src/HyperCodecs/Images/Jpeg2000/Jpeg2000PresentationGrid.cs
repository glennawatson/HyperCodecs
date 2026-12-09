// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Maps the single JPX layer, or a native image with CRG, back onto its contained codestream.</summary>
/// <param name="Size">The dimensions of the registered output at the requested reduction.</param>
/// <param name="Horizontal">The codestream's horizontal placement.</param>
/// <param name="Vertical">The codestream's vertical placement.</param>
/// <param name="Quantum">The original-grid distance between consecutive reduced positions.</param>
/// <param name="UsesLayer">Whether an explicit nonidentity CREG controls the axes.</param>
[DebuggerDisplay("{Size}, quantum {Quantum}, layer {UsesLayer}")]
internal readonly record struct Jpeg2000PresentationGrid(ImageSize Size, Jpeg2000PresentationGridPlacement Horizontal, Jpeg2000PresentationGridPlacement Vertical, long Quantum, bool UsesLayer)
{
    /// <summary>Gets whether registration is enabled.</summary>
    internal bool Active => Quantum != 0;

    /// <summary>Constructs a presentation grid from SIZ and the optional JPX CREG (T.801 M.11.7.7).</summary>
    /// <param name="native">The decoded image on the reduced SIZ grid.</param>
    /// <param name="original">The unreduced image bounds.</param>
    /// <param name="registration">The optional layer registration.</param>
    /// <param name="reduction">The number of discarded wavelet resolutions.</param>
    /// <returns>The presentation geometry at the same dyadic reduction.</returns>
    internal static Jpeg2000PresentationGrid Create(Jpeg2000PlanarInformation native, in Jpeg2000Bounds original, Jpeg2000LayerRegistration? registration, int reduction)
    {
        var quantum = 1L << reduction;
        return registration is { IsIdentity: false } layer
            ? new(GetLayerSize(original.Size, layer, quantum), new(original.Left, layer.GridX, layer.StepX, layer.OffsetX), new(original.Top, layer.GridY, layer.StepY, layer.OffsetY), quantum, true)
            : new(native.Size, new((long)native.Left * quantum, 1, 1, 0), new((long)native.Top * quantum, 1, 1, 0), quantum, false);
    }

    /// <summary>Sizes the scaled and displaced image on the layer grid before samples are decoded.</summary>
    /// <param name="original">The unreduced size from SIZ.</param>
    /// <param name="layer">The validated placement of the codestream.</param>
    /// <param name="quantum">The original-grid spacing between reduced positions.</param>
    /// <returns>The dimensions on the layer grid.</returns>
    internal static ImageSize GetLayerSize(ImageSize original, Jpeg2000LayerRegistration layer, long quantum) =>
        new(Extent(original.Width, layer.GridX, layer.StepX, layer.OffsetX, quantum), Extent(original.Height, layer.GridY, layer.StepY, layer.OffsetY, quantum));

    /// <summary>Applies the component's fractional sample-centre offsets to each layer axis (T.800 A.9.1).</summary>
    /// <param name="plane">The decoded component grid.</param>
    /// <param name="registration">The component's CRG offsets, or zero when omitted.</param>
    /// <returns>The axes for the component, or the native sampling rule when no placement applies.</returns>
    internal Jpeg2000PresentationGridAxes GetAxes(in Jpeg2000ComponentPlane plane, Jpeg2000ComponentRegistration registration)
    {
        var horizontal = plane.Size.Width > 1 && (UsesLayer || registration.Horizontal != 0)
            ? Horizontal.CreateAxis(plane.Left, plane.HorizontalSampling, Quantum, registration.Horizontal)
            : default;
        var vertical = plane.Size.Height > 1 && (UsesLayer || registration.Vertical != 0)
            ? Vertical.CreateAxis(plane.Top, plane.VerticalSampling, Quantum, registration.Vertical)
            : default;
        return new(horizontal, vertical);
    }

    /// <summary>Rounds the scaled and displaced single-layer extent outward onto the reduced layer grid.</summary>
    /// <param name="width">The unreduced source extent.</param>
    /// <param name="grid">The denominator of the registered layer spacing.</param>
    /// <param name="step">The layer scale numerator.</param>
    /// <param name="offset">The layer translation numerator.</param>
    /// <param name="quantum">The layer coordinate step at this reduction.</param>
    /// <returns>The number of output positions.</returns>
    /// <exception cref="InvalidDataException">The scaled extent does not fit an image dimension.</exception>
    private static int Extent(int width, ushort grid, byte step, byte offset, long quantum)
    {
        var divisor = grid * quantum;
        var extent = (((long)width * step) + offset + divisor - 1) / divisor;
        return extent <= int.MaxValue ? (int)extent : throw new InvalidDataException("The registered JPX layer dimensions are too large.");
    }
}
