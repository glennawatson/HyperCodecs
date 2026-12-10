// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>How a layer is composited onto the pixels beneath it.</summary>
/// <param name="Blend">How the colours mix.</param>
/// <param name="Operator">Which parts are kept.</param>
/// <param name="Opacity">The layer's opacity, from 0 to 1.</param>
[DebuggerDisplay("ImageCompositeOptions {Blend} {Operator} opacity {Opacity}")]
public readonly record struct ImageCompositeOptions(ImageLayerBlend Blend, ImageCompositeOperator Operator, float Opacity)
{
    /// <summary>Gets the usual layer: normal blending, source over, fully opaque.</summary>
    public static ImageCompositeOptions Normal => new(ImageLayerBlend.Normal, ImageCompositeOperator.SourceOver, 1);
}
