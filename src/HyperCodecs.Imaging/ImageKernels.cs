// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>Common 3 by 3 convolution kernels. Those that sum to zero keep alpha, so an opaque image stays opaque.</summary>
public static class ImageKernels
{
    /// <summary>The side of each kernel.</summary>
    private const int Side = 3;

    /// <summary>The centre weight of the sharpen kernel: one more than its four neighbours.</summary>
    private const float SharpenCentre = 5;

    /// <summary>The centre weight of the outline kernel: its eight neighbours.</summary>
    private const float OutlineCentre = 8;

    /// <summary>The weight nearest the centre in the Sobel and emboss kernels.</summary>
    private const float Strong = 2;

    /// <summary>The bias that lifts a zero-sum result to mid grey.</summary>
    private const float MidGrey = 0.5F;

    /// <summary>Gets a kernel that strengthens each pixel against its four neighbours.</summary>
    public static ImageKernel Sharpen { get; } = ImageKernel.Create(Side, Side, SharpenWeights);

    /// <summary>Gets a kernel that shows edges in every direction as light lines on black.</summary>
    public static ImageKernel Outline { get; } = ImageKernel.Create(Side, Side, OutlineWeights, new(1, 0, true));

    /// <summary>Gets a kernel that lights edges from one corner.</summary>
    public static ImageKernel Emboss { get; } = ImageKernel.Create(Side, Side, EmbossWeights, new(1, 0, true));

    /// <summary>Gets the Sobel kernel for changes across, on mid grey.</summary>
    public static ImageKernel SobelAcross { get; } = ImageKernel.Create(Side, Side, SobelAcrossWeights, new(1, MidGrey, true));

    /// <summary>Gets the Sobel kernel for changes down, on mid grey.</summary>
    public static ImageKernel SobelDown { get; } = ImageKernel.Create(Side, Side, SobelDownWeights, new(1, MidGrey, true));

    /// <summary>Gets a kernel that averages each pixel with its eight neighbours.</summary>
    public static ImageKernel Mean { get; } = ImageKernel.Create(Side, Side, [1, 1, 1, 1, 1, 1, 1, 1, 1]);

    /// <summary>Gets the sharpen weights.</summary>
    private static ReadOnlySpan<float> SharpenWeights => [0, -1, 0, -1, SharpenCentre, -1, 0, -1, 0];

    /// <summary>Gets the outline weights.</summary>
    private static ReadOnlySpan<float> OutlineWeights => [-1, -1, -1, -1, OutlineCentre, -1, -1, -1, -1];

    /// <summary>Gets the emboss weights.</summary>
    private static ReadOnlySpan<float> EmbossWeights => [-Strong, -1, 0, -1, 1, 1, 0, 1, Strong];

    /// <summary>Gets the Sobel weights across.</summary>
    private static ReadOnlySpan<float> SobelAcrossWeights => [-1, 0, 1, -Strong, 0, Strong, -1, 0, 1];

    /// <summary>Gets the Sobel weights down.</summary>
    private static ReadOnlySpan<float> SobelDownWeights => [-1, -Strong, -1, 0, 0, 0, 1, Strong, 1];
}
