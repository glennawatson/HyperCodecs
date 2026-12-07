// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Psd;

/// <summary>Unquantized samples of one Photoshop composite pixel.</summary>
/// <param name="First">The first colour component.</param>
/// <param name="Second">The second colour component.</param>
/// <param name="Third">The third colour component.</param>
/// <param name="Fourth">The fourth colour component, or one.</param>
/// <param name="Alpha">The opacity of the pixel.</param>
/// <param name="MatteAlpha">The opacity if the file stores matted samples, or one.</param>
internal readonly record struct PsdColorSample(float First, float Second, float Third, float Fourth, float Alpha, float MatteAlpha);
