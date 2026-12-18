// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>The input and output sizes of one decoded Zstandard frame.</summary>
/// <param name="Consumed">The frame bytes consumed.</param>
/// <param name="Written">The inflated bytes written.</param>
internal readonly record struct ZstandardFrameSize(int Consumed, int Written);
