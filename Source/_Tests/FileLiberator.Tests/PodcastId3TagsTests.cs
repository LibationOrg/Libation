using AaxDecrypter;
using DataLayer;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Lame;

namespace FileLiberator.Tests;

/// <summary>
/// Issue #1275: optional ID3 tag values for podcast episodes. Audible writes the episode title as the
/// Album tag and 1 as the Track tag for every episode, so these options may replace them with the
/// podcast's series name and the episode's series number.
/// </summary>
[TestClass]
[DoNotParallelize]
public class PodcastId3TagsTests
{
	[TestCleanup]
	public void Cleanup() => Configuration.RestoreSingletonInstance();

	private static Configuration NewConfig(bool allowLibationFixup = true)
	{
		var config = Configuration.CreateMockInstance();
		config.AllowLibationFixup = allowLibationFixup;
		config.UseSeriesNameForPodcastAlbum = false;
		config.UseSeriesNumberForPodcastTrack = false;
		return config;
	}

	private static Book Episode(string? seriesName = "The Sesame Street Podcast", int order = 3, ContentType contentType = ContentType.Episode)
	{
		var libraryBook = MockLibraryBook.CreateBook(title: "Family", contentType: contentType);
		if (seriesName is not null)
			libraryBook.AddSeries(seriesName, order);
		return libraryBook.Book;
	}

	[TestMethod]
	public void options_default_to_off_and_leave_podcast_tags_unchanged()
	{
		var config = Configuration.CreateMockInstance();

		Assert.IsFalse(config.UseSeriesNameForPodcastAlbum);
		Assert.IsFalse(config.UseSeriesNumberForPodcastTrack);
		Assert.IsNull(Episode().GetPodcastId3Tags(config));
	}

	[TestMethod]
	public void album_option_uses_the_series_name()
	{
		var config = NewConfig();
		config.UseSeriesNameForPodcastAlbum = true;

		Assert.AreEqual(new PodcastId3Tags(Album: "The Sesame Street Podcast", Track: null), Episode().GetPodcastId3Tags(config));
	}

	[TestMethod]
	public void track_option_uses_the_series_number()
	{
		var config = NewConfig();
		config.UseSeriesNumberForPodcastTrack = true;

		Assert.AreEqual(new PodcastId3Tags(Album: null, Track: "3"), Episode(order: 3).GetPodcastId3Tags(config));
	}

	[TestMethod]
	public void both_options_use_the_series_name_and_number()
	{
		var config = NewConfig();
		config.UseSeriesNameForPodcastAlbum = true;
		config.UseSeriesNumberForPodcastTrack = true;

		Assert.AreEqual(new PodcastId3Tags("The Sesame Street Podcast", "12"), Episode("  The Sesame Street Podcast  ", order: 12).GetPodcastId3Tags(config));
	}

	[TestMethod]
	public void non_podcast_books_are_not_changed()
	{
		var config = NewConfig();
		config.UseSeriesNameForPodcastAlbum = true;
		config.UseSeriesNumberForPodcastTrack = true;

		Assert.IsNull(Episode("Audiobook Series", contentType: ContentType.Product).GetPodcastId3Tags(config));
		Assert.IsNull(Episode("Podcast Series", contentType: ContentType.Parent).GetPodcastId3Tags(config));
	}

	[TestMethod]
	public void podcast_tag_options_require_libation_fixups()
	{
		var config = NewConfig(allowLibationFixup: false);
		config.UseSeriesNameForPodcastAlbum = true;
		config.UseSeriesNumberForPodcastTrack = true;

		Assert.IsNull(Episode().GetPodcastId3Tags(config));
	}

	[TestMethod]
	public void episode_without_series_is_not_changed()
	{
		var config = NewConfig();
		config.UseSeriesNameForPodcastAlbum = true;
		config.UseSeriesNumberForPodcastTrack = true;

		Assert.IsNull(Episode(seriesName: null).GetPodcastId3Tags(config));
	}

	[TestMethod]
	public void series_number_is_only_used_when_it_is_a_positive_whole_number()
	{
		var config = NewConfig();
		config.UseSeriesNumberForPodcastTrack = true;

		var zeroOrder = Episode(order: 0);
		Assert.IsNull(zeroOrder.GetPodcastId3Tags(config));

		var fractionalOrder = Episode(seriesName: null);
		fractionalOrder.UpsertSeries(new Series(new AudibleSeriesId("B0TEST1275"), "Podcast Series"), "2.1");
		Assert.IsNull(fractionalOrder.GetPodcastId3Tags(config));

		// the album option doesn't depend on the series number
		config.UseSeriesNameForPodcastAlbum = true;
		Assert.AreEqual(new PodcastId3Tags(Album: "Podcast Series", Track: null), fractionalOrder.GetPodcastId3Tags(config));
	}

	[TestMethod]
	public void lame_id3_tags_are_replaced_with_the_podcast_overrides()
	{
		var id3 = new ID3TagData("Libation") { Title = "Family", Artist = "Sesame Workshop", Album = "Family", Track = "1/1" };

		MpegUtil.ApplyPodcastId3Tags(id3, new PodcastId3Tags(Album: "The Sesame Street Podcast", Track: "3"));

		Assert.AreEqual("Family", id3.Title);
		Assert.AreEqual("Sesame Workshop", id3.Artist);
		Assert.AreEqual("The Sesame Street Podcast", id3.Album);
		Assert.AreEqual("3", id3.Track);
	}

	[TestMethod]
	public void split_m4b_parts_keep_their_part_track_number_when_the_track_override_is_enabled()
	{
		// ConvertToMp3: a split .m4b carries its own part number (e.g. 2/3), so that must win over
		// the episode-wide series number. The Album override still applies to every part.
		var podcastTags = new PodcastId3Tags(Album: "The Sesame Street Podcast", Track: "42");

		for (int part = 1; part <= 3; part++)
		{
			var effective = ConvertToMp3.WithoutTrackOverrideForSplitPart(podcastTags, totalTracks: 3);
			Assert.AreEqual(new PodcastId3Tags(Album: "The Sesame Street Podcast", Track: null), effective);

			var id3 = new ID3TagData("Libation") { Title = "Family", Album = "Family", Track = $"{part}/3" };
			MpegUtil.ApplyPodcastId3Tags(id3, effective);
			if (effective?.Track is null)
				id3.Track = ConvertToMp3.FormatTrackNumber(part, totalTracks: 3);

			Assert.AreEqual("The Sesame Street Podcast", id3.Album);
			Assert.AreEqual($"{part}/3", id3.Track);
		}
	}

	[TestMethod]
	public void unsplit_m4b_keeps_the_track_override()
	{
		var podcastTags = new PodcastId3Tags(Album: "The Sesame Street Podcast", Track: "42");
		var effective = ConvertToMp3.WithoutTrackOverrideForSplitPart(podcastTags, totalTracks: 1);
		Assert.AreEqual(podcastTags, effective);

		var id3 = new ID3TagData("Libation") { Title = "Family", Album = "Family", Track = "1/1" };
		MpegUtil.ApplyPodcastId3Tags(id3, effective);
		Assert.AreEqual("The Sesame Street Podcast", id3.Album);
		Assert.AreEqual("42", id3.Track);
	}

	[TestMethod]
	public void lame_id3_tags_are_unchanged_for_tags_without_an_override()
	{
		var id3 = new ID3TagData("Libation") { Title = "Family", Album = "Family", Track = "1/1" };

		MpegUtil.ApplyPodcastId3Tags(id3, null);
		MpegUtil.ApplyPodcastId3Tags(id3, new PodcastId3Tags());
		Assert.AreEqual("Family", id3.Album);
		Assert.AreEqual("1/1", id3.Track);

		MpegUtil.ApplyPodcastId3Tags(id3, new PodcastId3Tags(Track: "3"));
		Assert.AreEqual("Family", id3.Album);
		Assert.AreEqual("3", id3.Track);
		Assert.AreEqual("Family", id3.Title);
	}
}