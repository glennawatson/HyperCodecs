// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The marker table locations in a JPEG XS codestream.</summary>
/// <param name="ComponentsOffset">The byte offset of the component table.</param>
/// <param name="WeightsOffset">The byte offset of the weights table.</param>
/// <param name="WeightsLength">The byte length of the weights table.</param>
/// <param name="HasOptionalCoding">Whether an optional coding tool was signalled.</param>
internal readonly record struct JpegXsTables(int ComponentsOffset, int WeightsOffset, int WeightsLength, bool HasOptionalCoding);
