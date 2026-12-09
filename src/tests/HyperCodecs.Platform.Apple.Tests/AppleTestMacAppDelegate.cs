// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if APPKIT_TEST_HOST
using AppKit;
using Foundation;

namespace HyperCodecs.Tests;

/// <summary>
/// Runs the TUnit tests once the AppKit app has launched; <see cref="AppleTestRunner"/> exits with the result. The .NET 11 macOS SDK
/// starts the test app as an app bundle, and its macostest template runs the testing platform from an AppKit delegate like this one.
/// </summary>
[Register(nameof(AppleTestMacAppDelegate))]
internal sealed class AppleTestMacAppDelegate : NSApplicationDelegate
{
    /// <inheritdoc/>
    public override void DidFinishLaunching(NSNotification notification)
    {
        // AppKit waits for this method, so the tests run on the thread pool and exit the process when they finish.
        _ = Task.Run(AppleTestRunner.RunAsync);
    }

    /// <summary>Starts AppKit with this delegate and runs its loop until the tests exit the process.</summary>
    internal static void RunApplication()
    {
        NSApplication.Init();
        var application = NSApplication.SharedApplication;
        application.Delegate = new AppleTestMacAppDelegate();
        application.Run();
    }
}
#endif
