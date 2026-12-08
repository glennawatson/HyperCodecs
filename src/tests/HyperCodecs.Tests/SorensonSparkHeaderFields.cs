// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The fields of a hand-built Sorenson Spark picture header.</summary>
/// <param name="Version">The format version.</param>
/// <param name="SizeCode">The picture size code.</param>
/// <param name="Width">The custom width, written for size codes 0 and 1.</param>
/// <param name="Height">The custom height, written for size codes 0 and 1.</param>
/// <param name="PictureType">The picture type.</param>
/// <param name="Quantizer">The picture quantizer.</param>
/// <param name="ExtraBytes">How many extra information bytes follow the quantizer.</param>
internal readonly record struct SorensonSparkHeaderFields(int Version, int SizeCode, int Width, int Height, int PictureType, int Quantizer, int ExtraBytes);
