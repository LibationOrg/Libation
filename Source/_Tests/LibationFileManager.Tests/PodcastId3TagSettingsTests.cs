using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Reflection;

namespace LibationFileManager.Tests;

/// <summary>Issue #1275: podcast Album and Track ID3 tag options.</summary>
[TestClass]
[DoNotParallelize]
public class PodcastId3TagSettingsTests
{
	[TestCleanup]
	public void Cleanup() => Configuration.RestoreSingletonInstance();

	[TestMethod]
	public void OptionsDefaultToFalse()
	{
		var config = Configuration.CreateMockInstance();

		foreach (var name in new[] { nameof(Configuration.UseSeriesNameForPodcastAlbum), nameof(Configuration.UseSeriesNumberForPodcastTrack) })
		{
			Assert.IsFalse(config.Exists(name), $"{name} should not exist in a fresh configuration");
		}
		Assert.IsFalse(config.UseSeriesNameForPodcastAlbum);
		Assert.IsFalse(config.UseSeriesNumberForPodcastTrack);
	}

	[TestMethod]
	public void OptionsRoundTrip()
	{
		var config = Configuration.CreateMockInstance();

		config.UseSeriesNameForPodcastAlbum = true;
		config.UseSeriesNumberForPodcastTrack = true;

		Assert.IsTrue(config.UseSeriesNameForPodcastAlbum);
		Assert.IsTrue(config.UseSeriesNumberForPodcastTrack);
		Assert.IsTrue(config.Exists(nameof(Configuration.UseSeriesNameForPodcastAlbum)));
		Assert.IsTrue(config.Exists(nameof(Configuration.UseSeriesNumberForPodcastTrack)));
	}

	[TestMethod]
	public void OptionsHaveDescriptionAndHelpTextForCliAndSettingsUi()
	{
		foreach (var name in new[] { nameof(Configuration.UseSeriesNameForPodcastAlbum), nameof(Configuration.UseSeriesNumberForPodcastTrack) })
		{
			var property = typeof(Configuration).GetProperty(name)!;
			Assert.IsNotNull(property.GetCustomAttribute<System.ComponentModel.DescriptionAttribute>(), name);
			Assert.IsFalse(string.IsNullOrWhiteSpace(Configuration.GetDescription(name)), name);
			Assert.IsFalse(string.IsNullOrWhiteSpace(Configuration.GetHelpText(name)), name);
		}
	}
}