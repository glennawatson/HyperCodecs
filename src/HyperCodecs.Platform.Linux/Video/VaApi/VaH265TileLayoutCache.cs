// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Platform.Video.VaApi;

/// <summary>The most recent tile layout retained by one hardware decoder.</summary>
/// <param name="PictureParameters">The parameter set used to build the layout.</param>
/// <param name="Layout">The computed boundaries in coding tree blocks.</param>
internal readonly record struct VaH265TileLayoutCache(H265PictureParameterSet? PictureParameters, H265PictureLayout? Layout);
