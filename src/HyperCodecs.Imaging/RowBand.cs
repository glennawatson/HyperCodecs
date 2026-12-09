// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>A band of consecutive rows.</summary>
/// <param name="Top">The first row.</param>
/// <param name="Count">The number of rows.</param>
internal readonly record struct RowBand(int Top, int Count);
