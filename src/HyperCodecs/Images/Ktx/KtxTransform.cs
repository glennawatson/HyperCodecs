// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Ktx;

/// <summary>Maps file-ordered pixels to left-to-right, top-down, straight-alpha RGBA.</summary>
/// <param name="FlipX">Whether the stored rows run right-to-left.</param>
/// <param name="FlipY">Whether the stored rows run bottom-to-top.</param>
/// <param name="FlipZ">Whether the stored depth slices run outside-in.</param>
/// <param name="AlphaMode">The association between color samples and opacity.</param>
/// <param name="Swizzle">The four output selectors packed into an unsigned word.</param>
internal readonly record struct KtxTransform(bool FlipX, bool FlipY, bool FlipZ, KtxAlphaMode AlphaMode, uint Swizzle)
{
    /// <summary>The packed ASCII selectors for unmodified RGBA.</summary>
    internal const uint RedGreenBlueAlpha = 0x61626772U;

    /// <summary>Gets whether the file's pixels have no presentation transform.</summary>
    internal bool Identity => !FlipX && !FlipY && AlphaMode == KtxAlphaMode.Straight && Swizzle == RedGreenBlueAlpha;
}
