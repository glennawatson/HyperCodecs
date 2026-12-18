// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The arithmetic context choices for decoding a refinement bitmap.</summary>
/// <param name="CompactTemplate">Whether to use the 10-pixel template instead of the 13-pixel template.</param>
/// <param name="TypicalPrediction">Whether to allow implicit pixels in typical rows.</param>
/// <param name="OutputX">The adaptive template's X offset in the decoded bitmap.</param>
/// <param name="OutputY">The adaptive template's Y offset in the decoded bitmap.</param>
/// <param name="ReferenceX">The adaptive template's X offset in the reference bitmap.</param>
/// <param name="ReferenceY">The adaptive template's Y offset in the reference bitmap.</param>
internal readonly record struct RefinementSettings(
    bool CompactTemplate,
    bool TypicalPrediction,
    sbyte OutputX,
    sbyte OutputY,
    sbyte ReferenceX,
    sbyte ReferenceY);
