// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Interpolates and quantizes four stored image samples at a time.</summary>
internal static class BilinearVectors
{
    /// <summary>Interpolates between corresponding samples.</summary>
    /// <param name="first">The first input samples.</param>
    /// <param name="second">The second input samples.</param>
    /// <param name="weight">The contribution of the second samples.</param>
    /// <returns>The interpolated samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> LinearInterpolation(Vector128<float> first, Vector128<float> second, Vector128<float> weight) =>
        (first * (Vector128<float>.One - weight)) + (second * weight);

    /// <summary>Interpolates eight corresponding samples.</summary>
    /// <param name="first">The first input samples.</param>
    /// <param name="second">The second input samples.</param>
    /// <param name="weight">The contribution of the second samples.</param>
    /// <returns>The interpolated samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> LinearInterpolation(Vector256<float> first, Vector256<float> second, Vector256<float> weight) =>
        (first * (Vector256<float>.One - weight)) + (second * weight);

    /// <summary>Rounds four in-range samples to the nearest byte using ties to even.</summary>
    /// <param name="samples">The samples in native byte order.</param>
    /// <returns>The packed bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Pack(Vector128<float> samples)
    {
        var rounded = Vector128.ConvertToInt32Native(Vector128.Round(samples)).AsUInt32();
        var words = Vector128.Narrow(rounded, Vector128<uint>.Zero);
        return Vector128.Narrow(words, Vector128<ushort>.Zero).AsUInt32().ToScalar();
    }
}
