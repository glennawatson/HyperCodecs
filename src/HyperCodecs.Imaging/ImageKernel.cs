// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>
/// A convolution matrix following W3C Filter Effects' <c>feConvolveMatrix</c>: each result pixel is the weighted sum of the pixels
/// around it, divided by the divisor, plus the bias. Edge pixels repeat outward. It never changes once made, so one kernel may be
/// used on many threads.
/// </summary>
[DebuggerDisplay("ImageKernel {Width} × {Height} divisor {Divisor} bias {Bias} preserve alpha {PreserveAlpha}")]
public sealed class ImageKernel
{
    /// <summary>The widest or tallest kernel.</summary>
    private const int SideLimit = 31;

    /// <summary>The weights, row by row.</summary>
    private readonly float[] _weights;

    /// <summary>Initializes a new instance of the <see cref="ImageKernel"/> class.</summary>
    /// <param name="width">The columns.</param>
    /// <param name="height">The rows.</param>
    /// <param name="weights">The weights, which the kernel owns.</param>
    /// <param name="options">The divisor, bias and alpha handling.</param>
    private ImageKernel(int width, int height, float[] weights, in ImageKernelOptions options)
    {
        Width = width;
        Height = height;
        _weights = weights;
        Divisor = options.Divisor;
        Bias = options.Bias;
        PreserveAlpha = options.PreserveAlpha;
    }

    /// <summary>Gets the widest or tallest kernel.</summary>
    public static int MaximumSide => SideLimit;

    /// <summary>Gets the columns, an odd number.</summary>
    public int Width { get; }

    /// <summary>Gets the rows, an odd number.</summary>
    public int Height { get; }

    /// <summary>Gets the weights, row by row from the top left, as the matrix reads on the page.</summary>
    public ReadOnlySpan<float> Weights => _weights;

    /// <summary>Gets the number each weighted sum is divided by.</summary>
    public float Divisor { get; }

    /// <summary>Gets the amount added after dividing, from 0 to 1 of the channel range.</summary>
    public float Bias { get; }

    /// <summary>Gets a value indicating whether only the colour is convolved, on straight colour, and alpha is kept.</summary>
    public bool PreserveAlpha { get; }

    /// <summary>Makes a kernel. With no divisor given, the divisor is the sum of the weights, or 1 when they sum to 0.</summary>
    /// <param name="width">The columns, an odd number up to <see cref="MaximumSide"/>.</param>
    /// <param name="height">The rows, an odd number up to <see cref="MaximumSide"/>.</param>
    /// <param name="weights">The weights, row by row from the top left.</param>
    /// <param name="options">The divisor, bias and alpha handling.</param>
    /// <returns>The kernel.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side is even or outside 1 to <see cref="MaximumSide"/>, or the divisor or bias is unusable.</exception>
    /// <exception cref="ArgumentException">The weights do not fill the matrix, or one is not finite.</exception>
    public static ImageKernel Create(int width, int height, ReadOnlySpan<float> weights, in ImageKernelOptions options)
    {
        CheckSide(width, nameof(width));
        CheckSide(height, nameof(height));
        if (weights.Length != width * height)
        {
            throw new ArgumentException("There must be one weight for each place in the matrix.", nameof(weights));
        }

        float total = 0;
        foreach (var weight in weights)
        {
            if (!float.IsFinite(weight))
            {
                throw new ArgumentException("Every weight must be finite.", nameof(weights));
            }

            total += weight;
        }

        var divisor = options.Divisor;
        if (divisor == 0)
        {
            divisor = total == 0 ? 1 : total;
        }

        if (!float.IsFinite(divisor) || !float.IsFinite(options.Bias))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The divisor and bias must be finite.");
        }

        return new(width, height, weights.ToArray(), options with { Divisor = divisor });
    }

    /// <summary>Makes a kernel that divides by the sum of its weights, with no bias, convolving alpha too.</summary>
    /// <param name="width">The columns, an odd number.</param>
    /// <param name="height">The rows, an odd number.</param>
    /// <param name="weights">The weights, row by row from the top left.</param>
    /// <returns>The kernel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageKernel Create(int width, int height, ReadOnlySpan<float> weights) => Create(width, height, weights, default);

    /// <summary>Throws unless a side is odd and within the limit.</summary>
    /// <param name="side">The side.</param>
    /// <param name="parameterName">The parameter name.</param>
    /// <exception cref="ArgumentOutOfRangeException">The side is even or out of range.</exception>
    private static void CheckSide(int side, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(side, parameterName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(side, SideLimit, parameterName);
        if ((side & 1) == 0)
        {
            throw new ArgumentOutOfRangeException(parameterName, side, "A kernel side must be odd, so it has a centre.");
        }
    }
}
