// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>Reads state that a decoder object is given after it is built, and fails clearly when it is used before it has any.</summary>
internal static class RequiredState
{
    /// <summary>Gets a value that the owner must have set before using it.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value, which is <see langword="null"/> until the owner sets it.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidOperationException">The owner has not set the value.</exception>
    internal static T Value<T>(T? value)
        where T : class => value ?? throw new InvalidOperationException("A decoder object was used before it was given its state.");
}
