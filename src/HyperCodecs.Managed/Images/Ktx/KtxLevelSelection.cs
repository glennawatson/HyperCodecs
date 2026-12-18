// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Ktx;

/// <summary>The checked position of an image within a stored mipmap level.</summary>
/// <param name="Level">The zero-based mipmap level.</param>
/// <param name="Image">The linear subimage index in that level.</param>
internal readonly record struct KtxLevelSelection(int Level, int Image);
