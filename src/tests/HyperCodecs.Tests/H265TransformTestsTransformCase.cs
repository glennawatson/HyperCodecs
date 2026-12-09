// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One transform case.</summary>
/// <param name="Log2Size">The base 2 logarithm of the block side.</param>
/// <param name="DiscreteSineTransform">Whether the block uses the DST.</param>
/// <param name="BitDepth">The bit depth of the samples.</param>
public readonly record struct H265TransformTestsTransformCase(int Log2Size, bool DiscreteSineTransform, int BitDepth);
