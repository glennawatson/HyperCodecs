// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Maps an original glyph to its compact representative and records the change in ink.</summary>
/// <param name="Index">The representative index, complemented when the bitmap differs.</param>
/// <param name="InkDelta">The representative's ink count minus the original ink count.</param>
internal readonly record struct GlyphReplacement(int Index, int InkDelta);
