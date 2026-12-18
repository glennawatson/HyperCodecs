// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Selects an image within a KTX texture. All indices are zero-based.</summary>
/// <param name="Level">The mipmap level, starting with the largest image.</param>
/// <param name="Layer">The texture array layer.</param>
/// <param name="Face">The cube face in +X, -X, +Y, -Y, +Z, -Z order.</param>
/// <param name="Slice">The depth slice.</param>
[System.Diagnostics.DebuggerDisplay("KtxSubimage: {ToString(),nq}")]
public readonly record struct KtxSubimage(int Level, int Layer, int Face, int Slice);
