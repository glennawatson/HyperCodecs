// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>A bitmap reference at a nonnegative page coordinate.</summary>
/// <param name="X">The symbol's left column.</param>
/// <param name="Y">The symbol's top row.</param>
/// <param name="Identifier">The index of the bitmap before sorting it into height classes.</param>
internal readonly record struct SharedSymbolInstance(int X, int Y, int Identifier);
