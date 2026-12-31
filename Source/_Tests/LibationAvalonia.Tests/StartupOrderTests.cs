using LibationFileManager;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace LibationAvalonia.Tests;

/// <summary>
/// After an interrupted upgrade, a new Libation can run with an old LibationFileManager.dll and must still get
/// to its recovery notice. Naming a type the old file lacks makes the whole method fail to start. See issue #2001.
/// </summary>
[TestClass]
public class StartupOrderTests
{
	[TestMethod]
	public void Startup_does_not_name_the_color_themes_before_the_recovery_notice()
	{
		var startup = typeof(App).GetMethod(nameof(App.OnFrameworkInitializationCompleted))!;
		var called = CalledMethods(startup).ToArray();

		Assert.IsNotEmpty(called);
		CollectionAssert.AreEqual(Array.Empty<string>(), called.Where(NamesColorScheme).Select(m => m.Name).ToArray());

		var applyDefault = called.Single(m => m.Name == "ApplyDefaultTheme");
		Assert.IsTrue(applyDefault.MethodImplementationFlags.HasFlag(MethodImplAttributes.NoInlining));
		Assert.IsTrue(CalledMethods(applyDefault).Any(NamesColorScheme), "this check would not notice a color theme");
	}

	private static bool NamesColorScheme(MethodBase method)
		=> method.GetParameters().Any(p => p.ParameterType == typeof(Configuration.ColorScheme));

	private static IEnumerable<MethodBase> CalledMethods(MethodBase method)
	{
		const byte Call = 0x28, CallVirt = 0x6F;
		var il = method.GetMethodBody()!.GetILAsByteArray()!;
		for (var i = 0; i + 4 < il.Length; i++)
		{
			if (il[i] is not (Call or CallVirt))
				continue;

			MethodBase? called = null;
			try { called = method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1)); }
			catch (ArgumentException) { } // these bytes were not a call after all
			if (called is not null)
				yield return called;
		}
	}
}
