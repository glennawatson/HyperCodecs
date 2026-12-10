// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>
/// The Porter-Duff factors of an operator written so every operator is one formula: the layer is weighted by
/// <c>SourceBase + SourceByBackdropAlpha × αb</c> and the pixels beneath by <c>BackdropBase + BackdropBySourceAlpha × αs</c>.
/// </summary>
/// <param name="SourceBase">The constant part of the layer's factor.</param>
/// <param name="SourceByBackdropAlpha">The part of the layer's factor that scales with the backdrop's alpha.</param>
/// <param name="BackdropBase">The constant part of the backdrop's factor.</param>
/// <param name="BackdropBySourceAlpha">The part of the backdrop's factor that scales with the layer's alpha.</param>
[DebuggerDisplay("CompositeFactors SourceBase {SourceBase}, SourceByBackdropAlpha {SourceByBackdropAlpha}, BackdropBase {BackdropBase}, BackdropBySourceAlpha {BackdropBySourceAlpha}")]
internal readonly record struct CompositeFactors(float SourceBase, float SourceByBackdropAlpha, float BackdropBase, float BackdropBySourceAlpha)
{
    /// <summary>Gets the factors of an operator.</summary>
    /// <param name="compositeOperator">The operator.</param>
    /// <returns>The factors.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The operator is unknown.</exception>
    internal static CompositeFactors For(ImageCompositeOperator compositeOperator) => compositeOperator switch
    {
        ImageCompositeOperator.Clear => new(0, 0, 0, 0),
        ImageCompositeOperator.Copy => new(1, 0, 0, 0),
        ImageCompositeOperator.SourceOver => new(1, 0, 1, -1),
        ImageCompositeOperator.DestinationOver => new(1, -1, 1, 0),
        ImageCompositeOperator.SourceIn => new(0, 1, 0, 0),
        ImageCompositeOperator.DestinationIn => new(0, 0, 0, 1),
        ImageCompositeOperator.SourceOut => new(1, -1, 0, 0),
        ImageCompositeOperator.DestinationOut => new(0, 0, 1, -1),
        ImageCompositeOperator.SourceAtop => new(0, 1, 1, -1),
        ImageCompositeOperator.DestinationAtop => new(1, -1, 0, 1),
        ImageCompositeOperator.Xor => new(1, -1, 1, -1),
        ImageCompositeOperator.Lighter => new(1, 0, 1, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(compositeOperator), compositeOperator, "Unknown composite operator."),
    };
}
