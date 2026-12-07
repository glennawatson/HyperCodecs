// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>An interval of ink on one packed bitmap row.</summary>
/// <param name="Left">The first black pixel.</param>
/// <param name="Right">The first pixel after the interval.</param>
/// <param name="Y">The row containing the interval.</param>
internal readonly record struct InkRun(int Left, int Right, int Y);
