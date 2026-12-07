// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The dimensions and bounded products of the axes in one FITS header.</summary>
/// <param name="Width">The first axis length.</param>
/// <param name="Height">The second axis length, or one when absent.</param>
/// <param name="Planes">The product of higher axes.</param>
/// <param name="Tail">The product of all axes except the first.</param>
/// <param name="Elements">The product of all axes, or zero for an empty array.</param>
internal readonly record struct FitsShape(long Width, long Height, long Planes, long Tail, long Elements);
