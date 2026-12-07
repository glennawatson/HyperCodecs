// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>A slice scheduled by the encoder, including its macroblock count.</summary>
/// <param name="Region">The position, width and quantizer.</param>
/// <param name="MacroblockCount">The number of macroblocks to write.</param>
internal readonly record struct H263SliceTile(H263SliceRegion Region, int MacroblockCount);
