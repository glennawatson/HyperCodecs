// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Eps;

/// <summary>Applies one recognized drawing command without evaluating a PostScript name.</summary>
/// <param name="state">The local graphics state.</param>
/// <param name="operands">The local numeric operand stack.</param>
internal delegate void EpsOperator(scoped ref EpsDrawingState state, scoped ref EpsOperands operands);
