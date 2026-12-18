using AudibleUtilities.Widevine;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.IO;
using System.Text;

namespace AudibleUtilities.Tests;

[TestClass]
public class MpegDashTests
{
	[TestMethod]
	public void DescribePsshs_returns_all_matching_widevine_entries()
	{
		const string mpd = """
			<?xml version="1.0" encoding="utf-8"?>
			<MPD xmlns="urn:mpeg:dash:schema:mpd:2011" xmlns:cenc="urn:mpeg:cenc:2013">
			  <Period>
			    <AdaptationSet id="1" contentType="audio" mimeType="audio/mp4">
			      <Representation id="rep1" codecs="mp4a.40.42" />
			      <ContentProtection schemeIdUri="urn:uuid:edef8ba9-79d6-4ace-a3c8-27dcd51d21ed" cenc:default_KID="11111111-2222-3333-4444-555555555555">
			        <cenc:pssh>AAAA</cenc:pssh>
			      </ContentProtection>
			    </AdaptationSet>
			    <AdaptationSet id="2" contentType="audio" mimeType="audio/mp4">
			      <Representation id="rep2" codecs="ec-3" />
			      <ContentProtection schemeIdUri="urn:uuid:edef8ba9-79d6-4ace-a3c8-27dcd51d21ed">
			        <cenc:pssh>BBBB</cenc:pssh>
			      </ContentProtection>
			      <ContentProtection schemeIdUri="urn:uuid:9a04f079-9840-4286-ab92-e65be0885f95">
			        <cenc:pssh>IGNORED_PLAYREADY</cenc:pssh>
			      </ContentProtection>
			    </AdaptationSet>
			  </Period>
			</MPD>
			""";

		using var ms = new MemoryStream(Encoding.UTF8.GetBytes(mpd));
		var dash = new MpegDash(ms);

		var psshs = dash.DescribePsshs(Cdm.WidevineContentProtection);

		Assert.HasCount(2, psshs);
		StringAssert.Contains(psshs[0], "id=1");
		StringAssert.Contains(psshs[0], "codecs=mp4a.40.42");
		StringAssert.Contains(psshs[0], "default_KID=11111111-2222-3333-4444-555555555555");
		StringAssert.Contains(psshs[0], "pssh=AAAA");
		StringAssert.Contains(psshs[1], "id=2");
		StringAssert.Contains(psshs[1], "codecs=ec-3");
		StringAssert.Contains(psshs[1], "pssh=BBBB");
	}
}
