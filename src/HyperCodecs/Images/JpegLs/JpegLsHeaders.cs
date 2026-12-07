// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>The effective frame-level and scan-level headers.</summary>
/// <param name="Frame">The image frame.</param>
/// <param name="Preset">The coding presets currently in effect.</param>
/// <param name="RestartInterval">The number of rows between restart markers.</param>
/// <param name="ExtendedSize">The extended frame size if enabled.</param>
/// <param name="DelayedSizeMarker">The marker directly after the first scan that defined height, or zero.</param>
internal readonly record struct JpegLsHeaders(
    JpegLsFrame Frame,
    JpegLsPreset Preset,
    uint RestartInterval,
    ImageSize ExtendedSize,
    byte DelayedSizeMarker);
