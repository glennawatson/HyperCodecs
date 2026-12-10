// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>What counts as background while trimming.</summary>
/// <param name="Word">The premultiplied background pixel.</param>
/// <param name="Tolerance">The largest channel difference that still counts as background.</param>
internal readonly record struct TrimTest(uint Word, byte Tolerance);
