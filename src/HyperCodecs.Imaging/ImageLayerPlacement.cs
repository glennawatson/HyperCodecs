// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>Where a layer lands on the image beneath and how it is composited.</summary>
/// <param name="X">Where the layer's left edge lands.</param>
/// <param name="Y">Where the layer's top edge lands.</param>
/// <param name="Options">The blend, the operator and the opacity.</param>
[DebuggerDisplay("ImageLayerPlacement ({X}, {Y}) {Options}")]
public readonly record struct ImageLayerPlacement(int X, int Y, ImageCompositeOptions Options);
