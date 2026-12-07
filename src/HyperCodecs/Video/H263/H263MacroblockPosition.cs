// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The position of one H.263 macroblock in the picture.</summary>
/// <param name="Column">The zero-based macroblock column.</param>
/// <param name="Row">The zero-based macroblock row.</param>
internal readonly record struct H263MacroblockPosition(int Column, int Row);
