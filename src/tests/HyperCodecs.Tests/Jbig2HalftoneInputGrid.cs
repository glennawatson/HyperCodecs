// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>The grid dimensions and its fixed-point vector.</summary>
/// <param name="Size">The number of horizontal and vertical gray values.</param>
/// <param name="X">The signed fixed-point X origin.</param>
/// <param name="Y">The signed fixed-point Y origin.</param>
/// <param name="StepX">The unsigned X step of the basis vector.</param>
/// <param name="StepY">The unsigned Y step of the basis vector.</param>
internal readonly record struct Jbig2HalftoneInputGrid(ImageSize Size, int X, int Y, ushort StepX, ushort StepY);
