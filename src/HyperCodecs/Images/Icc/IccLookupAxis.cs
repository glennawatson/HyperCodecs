// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Describes one axis of a selected ICC interpolation cell.</summary>
/// <param name="Stride">The number of bytes between successive points on this axis.</param>
/// <param name="Fraction">The position between the two bounding points.</param>
internal readonly record struct IccLookupAxis(int Stride, float Fraction);
