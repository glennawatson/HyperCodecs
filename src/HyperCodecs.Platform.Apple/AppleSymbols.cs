// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform;

/// <summary>Reads the constants Apple's frameworks export as variables.</summary>
internal static unsafe class AppleSymbols
{
    /// <summary>Finds an exported variable.</summary>
    /// <param name="framework">The path of the framework.</param>
    /// <param name="name">The exported name.</param>
    /// <returns>Where the variable is, or zero when the framework or the name is missing.</returns>
    internal static nint Address(string framework, string name) =>
        NativeLibrary.TryLoad(framework, out var library) && NativeLibrary.TryGetExport(library, name, out var address) ? address : 0;

    /// <summary>Reads an exported variable that holds a reference, such as a <c>CFStringRef</c> key.</summary>
    /// <param name="framework">The path of the framework.</param>
    /// <param name="name">The exported name.</param>
    /// <returns>The reference, or zero when the framework or the name is missing.</returns>
    internal static nint Value(string framework, string name)
    {
        var address = Address(framework, name);
        return address == 0 ? 0 : *(nint*)address;
    }
}
