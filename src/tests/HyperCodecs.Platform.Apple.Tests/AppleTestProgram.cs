// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

// Top-level statements, because TUnit forbids a declared Main. The UIKit or AppKit run loop keeps the app alive while the delegate runs the tests.
#if IOS || TVOS || MACCATALYST
UIKit.UIApplication.Main(args, null, typeof(HyperCodecs.Tests.AppleTestAppDelegate));
#elif APPKIT_TEST_HOST
AppKit.NSApplication.Init();
var application = AppKit.NSApplication.SharedApplication;
application.Delegate = new HyperCodecs.Tests.AppleTestMacAppDelegate();
application.Run();
#endif
