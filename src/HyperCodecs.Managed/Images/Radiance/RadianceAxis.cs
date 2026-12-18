// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Radiance;

/// <summary>One axis from the Radiance resolution string.</summary>
/// <param name="IsHorizontal">Whether the axis is X rather than Y.</param>
/// <param name="Reversed">Whether the axis runs against the top-down output order.</param>
/// <param name="Length">The number of pixels along this axis.</param>
internal readonly record struct RadianceAxis(bool IsHorizontal, bool Reversed, int Length);
