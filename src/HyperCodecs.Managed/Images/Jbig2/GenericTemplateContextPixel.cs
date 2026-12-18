// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>A valid row-local neighbour and its place in the context number.</summary>
/// <param name="Origin">The absolute bit address at column zero, before horizontal clipping.</param>
/// <param name="Shift">The position of this neighbour in the context number.</param>
internal readonly record struct GenericTemplateContextPixel(long Origin, int Shift);
