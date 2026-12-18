// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Frame-local decoding options and the single tile's byte offset.</summary>
/// <param name="TileOffset">The tile's starting byte within the frame open bitstream unit.</param>
/// <param name="BaseQuantizer">The frame quantizer index.</param>
/// <param name="SelectTransformSize">True when transform size is selected in the block syntax.</param>
/// <param name="ScreenTools">True when an average block may use a palette.</param>
/// <param name="UpdateCumulativeDistribution">True when decoded symbols adapt later probabilities.</param>
internal readonly record struct Av1StillFrame(int TileOffset, int BaseQuantizer, bool SelectTransformSize, bool ScreenTools, bool UpdateCumulativeDistribution);
