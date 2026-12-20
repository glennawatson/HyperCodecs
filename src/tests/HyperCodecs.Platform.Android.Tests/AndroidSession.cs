// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace HyperCodecs.Tests;

/// <summary>Retrieves the managed session while the simulated native handle is still live.</summary>
internal static class AndroidSession
{
    /// <summary>Keeps the owning handle alive until the session has a managed reference.</summary>
    /// <typeparam name="T">The managed session.</typeparam>
    /// <param name="handle">The session handle.</param>
    /// <returns>The referenced session.</returns>
    internal static T Get<T>(SafeHandle handle)
        where T : class
    {
        SafeHandleMarshaller<SafeHandle>.ManagedToUnmanagedIn lease = default;
        try
        {
            lease.FromManaged(handle);
            return (T)GCHandle.FromIntPtr(lease.ToUnmanaged()).Target!;
        }
        finally
        {
            lease.Free();
        }
    }
}
