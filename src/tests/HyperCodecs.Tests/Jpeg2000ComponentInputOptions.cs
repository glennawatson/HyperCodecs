// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>The packet order and marker placement of the generated codestream.</summary>
/// <param name="Progression">The order of the packets.</param>
/// <param name="Layered">Whether there is a refinement packet for each component.</param>
/// <param name="Scope">The location and precedence of the QCC overrides.</param>
internal readonly record struct Jpeg2000ComponentInputOptions(Jpeg2000Progression Progression, bool Layered, Jpeg2000ComponentInput.Scope Scope);
