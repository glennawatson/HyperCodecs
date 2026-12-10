// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>How a line is drawn: its width, its ends and its corners.</summary>
/// <param name="Width">The width in pixels, centred on the line.</param>
/// <param name="Cap">How open ends are drawn.</param>
/// <param name="Join">How corners are drawn.</param>
[DebuggerDisplay("ImageStroke {Width} {Cap} {Join}")]
public readonly record struct ImageStroke(float Width, ImageLineCap Cap, ImageLineJoin Join);
