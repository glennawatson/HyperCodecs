// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Pict;

/// <summary>A signed QuickDraw coordinate or size.</summary>
/// <param name="Y">The vertical component.</param>
/// <param name="X">The horizontal component.</param>
internal readonly record struct PictPoint(int Y, int X);
