// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The source shift, allowed tile range and coded shift for a forward point transform.</summary>
/// <param name="SourceShift">The level shift to undo on the input buffer.</param>
/// <param name="CodedShift">The level shift to subtract before the wavelet transform.</param>
/// <param name="Minimum">The minimum source sample accepted by this tile.</param>
/// <param name="Maximum">The maximum source sample accepted by this tile.</param>
internal readonly record struct Jpeg2000ForwardPointRange(long SourceShift, long CodedShift, long Minimum, long Maximum)
{
    /// <summary>Restores the native input sample and checks the active tile's range.</summary>
    /// <typeparam name="TSample">The signed integer storage.</typeparam>
    /// <param name="shifted">The staged sample with the source plane's level shift applied.</param>
    /// <returns>The unshifted sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal long Read<TSample>(TSample shifted)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var sample = long.CreateChecked(shifted) + SourceShift;
        ArgumentOutOfRangeException.ThrowIfLessThan(sample, Minimum, "samples");
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sample, Maximum, "samples");
        return sample;
    }
}
