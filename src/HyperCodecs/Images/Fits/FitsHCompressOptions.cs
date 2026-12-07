// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Options for encoding two-dimensional HCOMPRESS_1 tiles.</summary>
/// <param name="Scale">The absolute coefficient quantization step. Zero and one are lossless.</param>
[DebuggerDisplay("HCOMPRESS scale {Scale}")]
public readonly record struct FitsHCompressOptions(int Scale);
