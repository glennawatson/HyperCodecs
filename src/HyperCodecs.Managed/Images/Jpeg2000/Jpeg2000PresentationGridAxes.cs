// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Combines the horizontal and vertical sampling transforms of a component.</summary>
/// <param name="Horizontal">The native or registered horizontal axis.</param>
/// <param name="Vertical">The native or registered vertical axis.</param>
[DebuggerDisplay("{Horizontal}, {Vertical}")]
internal readonly record struct Jpeg2000PresentationGridAxes(Jpeg2000RegistrationAxis Horizontal, Jpeg2000RegistrationAxis Vertical);
