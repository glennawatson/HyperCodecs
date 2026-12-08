// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The primary and secondary text coordinates before adding the symbol's extent.</summary>
/// <param name="Along">The primary coordinate along the strip.</param>
/// <param name="Across">The secondary coordinate.</param>
internal readonly record struct TextPoint(int Along, int Across);
