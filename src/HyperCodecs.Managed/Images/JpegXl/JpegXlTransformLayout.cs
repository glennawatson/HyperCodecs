// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The stored channel layout and its workspace requirements.</summary>
/// <param name="Channels">The number of encoded channels.</param>
/// <param name="Transforms">The number of transforms to undo.</param>
/// <param name="EncodedSamples">The sample extent before undoing transforms.</param>
/// <param name="TotalSamples">The workspace needed for sample storage and inverse transforms.</param>
/// <param name="MaximumWidth">The widest encoded channel.</param>
internal readonly record struct JpegXlTransformLayout(int Channels, int Transforms, int EncodedSamples, int TotalSamples, int MaximumWidth);
