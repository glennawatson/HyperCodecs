// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>A unique packed bitmap referenced by positions on one or more pages.</summary>
/// <param name="Size">The dimensions of the trimmed glyph.</param>
/// <param name="Offset">The byte offset in the shared bitmap arena.</param>
/// <param name="Length">The occupied byte count in the arena.</param>
/// <param name="Previous">The previous glyph with the same hash, or -1.</param>
internal readonly record struct SharedSymbol(ImageSize Size, int Offset, int Length, int Previous);
