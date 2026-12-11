using System;
using System.Collections;
using Sedulous.Core;
using Sedulous.GUI;

namespace Sedulous.GUI.Gamekit.Tests;

/// What the ported screen stack suite holds back: the one case that drops a stack's last reference.
/// The rest is in Diligent.GUI.Gamekit.Tests/ScreenStackTests.cs.
class ScreenStackTests
{
	[Test]
	public static void AStackGoneLeavesItsScreensOnNoStack()
	{
		let screen = new Screen();
		defer screen.ReleaseRef();
		let stack = new ScreenStack();
		Test.Assert(stack.Push(screen) == screen);
		Test.Assert(screen.Stack == stack);
		stack.ReleaseRef(); // the last reference: the stack goes
		Test.Assert(screen.Stack == null);
		Test.Assert(screen.Parent == null);
	}

}
