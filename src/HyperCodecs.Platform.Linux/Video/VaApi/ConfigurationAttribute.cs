// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Video.VaApi;

/// <summary>A <c>VAConfigAttrib</c>: one setting of a decoder configuration.</summary>
/// <param name="Type">Which setting.</param>
/// <param name="Value">The value.</param>
[DebuggerDisplay("ConfigurationAttribute:{Type} = {Value}")]
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct ConfigurationAttribute(int Type, uint Value);
