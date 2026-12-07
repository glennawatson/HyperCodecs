// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Ffv1;

/// <summary>The modular sample arithmetic for high-precision YCbCr in RFC 9043 §§3.3.1 and 3.8.</summary>
/// <param name="Bits">The declared bit depth, from 9 through 16.</param>
internal readonly record struct Ffv1WideSamples(int Bits)
{
    /// <summary>The maximum sample precision.</summary>
    internal const int MaximumBits = 16;

    /// <summary>The bit that changes the order of signed 16-bit samples.</summary>
    private const ushort SignedOrder = 1 << (MaximumBits - 1);

    /// <summary>Gets the maximum stored sample value.</summary>
    internal int Mask => (1 << Bits) - 1;

    /// <summary>Gets the bit that turns unsigned order into signed order for 16-bit YCbCr.</summary>
    internal ushort PredictorBias => Bits == MaximumBits ? SignedOrder : (ushort)0;

    /// <summary>Predicts a stored sample from its three nearest neighbours.</summary>
    /// <param name="left">The preceding sample in the row.</param>
    /// <param name="top">The sample directly above.</param>
    /// <param name="diagonal">The sample at the upper left.</param>
    /// <param name="bias">The bit to invert to get the required sample ordering.</param>
    /// <returns>The predicted sample in its unsigned representation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Predict(int left, int top, int diagonal, int bias) => Ffv1Prediction.Median(left ^ bias, top ^ bias, diagonal ^ bias) ^ bias;
}
