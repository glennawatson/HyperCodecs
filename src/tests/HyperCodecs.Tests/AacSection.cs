// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A run of bands that share a codebook.</summary>
/// <param name="Book">The codebook.</param>
/// <param name="Length">The bands.</param>
public sealed record AacSection(int Book, int Length);
