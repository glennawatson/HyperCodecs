// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The effect of substitutions before any overlap between the new glyphs.</summary>
/// <param name="Substituted">Whether the page uses a changed glyph.</param>
/// <param name="InkDelta">The difference in ink before OR composition.</param>
internal readonly record struct BilevelSymbolLayoutPageVariation(bool Substituted, long InkDelta);
