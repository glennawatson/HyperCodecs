// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Locates a decoded high throughput set within the coded bit-planes (T.814 7.6).</summary>
/// <param name="Plane">The absolute bit position of the cleanup pass.</param>
/// <param name="Refined">Whether the coefficients carry the two SigProp and MagRef tag bits.</param>
internal readonly record struct Jpeg2000HighThroughputSetPosition(int Plane, bool Refined);
