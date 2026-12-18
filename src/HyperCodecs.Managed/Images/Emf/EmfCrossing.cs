// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Emf;

/// <summary>A scanline crossing in device space.</summary>
/// <param name="X">The horizontal crossing coordinate.</param>
/// <param name="Direction">The vertical edge direction for winding fill.</param>
internal readonly record struct EmfCrossing(double X, int Direction) : IComparable<EmfCrossing>
{
    /// <summary>Orders crossings from left to right.</summary>
    /// <param name="other">The crossing to compare.</param>
    /// <returns>The relative horizontal order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(EmfCrossing other) => X.CompareTo(other.X);
}
