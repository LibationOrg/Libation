using Mpeg4Lib.Boxes;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;

namespace AudibleUtilities.Widevine;

public class MpegDash
{
	private const string MpegDashNamespace = "urn:mpeg:dash:schema:mpd:2011";
	private const string CencNamespace = "urn:mpeg:cenc:2013";
	private const string UuidPreamble = "urn:uuid:";
	private XElement DashMpd { get; }
	private static XmlNamespaceManager NamespaceManager { get; } = new(new NameTable());
	static MpegDash()
	{
		NamespaceManager.AddNamespace("dash", MpegDashNamespace);
		NamespaceManager.AddNamespace("cenc", CencNamespace);
	}

	public MpegDash(Stream contents)
	{
		DashMpd = XElement.Load(contents);
	}

	public bool TryGetUri(Uri baseUri, [NotNullWhen(true)] out Uri? fileUri)
	{
		foreach (var baseUrl in DashMpd.XPathSelectElements("/dash:Period/dash:AdaptationSet/dash:Representation/dash:BaseURL", NamespaceManager))
		{
			try
			{
				fileUri = new Uri(baseUri, baseUrl.Value);
				return true;
			}
			catch
			{
				fileUri = null;
				return false;
			}
		}
		fileUri = null;
		return false;
	}

	private static bool matchesScheme(XElement psshEle, Guid protectionSystemId)
		=> psshEle.Parent?.Attribute(XName.Get("schemeIdUri"))?.Value is string uuid
		&& uuid.Equals(UuidPreamble + protectionSystemId.ToString(), StringComparison.OrdinalIgnoreCase);

	public bool TryGetPssh(Guid protectionSystemId, [NotNullWhen(true)] out PsshBox? pssh)
	{
		foreach (var psshEle in DashMpd.XPathSelectElements("/dash:Period/dash:AdaptationSet/dash:ContentProtection/cenc:pssh", NamespaceManager))
		{
			if (psshEle?.Value?.Trim() is string psshStr && matchesScheme(psshEle, protectionSystemId))
			{
				Span<byte> buffer = new byte[psshStr.Length * 3 / 4];
				if (Convert.TryFromBase64String(psshStr, buffer, out var written))
				{
					using var ms = new MemoryStream(buffer.Slice(0, written).ToArray());
					pssh = BoxFactory.CreateBox(ms, null) as PsshBox;
					return pssh is not null;
				}
			}
		}
		pssh = null;
		return false;
	}

	/// <summary>
	/// Returns a diagnostic summary of all &lt;cenc:pssh&gt; entries matching <paramref name="protectionSystemId"/>
	/// (non-secret DASH manifest metadata) for troubleshooting Widevine DRM license errors.
	/// </summary>
	public IReadOnlyList<string> DescribePsshs(Guid protectionSystemId)
	{
		var results = new List<string>();
		foreach (var psshEle in DashMpd.XPathSelectElements("/dash:Period/dash:AdaptationSet/dash:ContentProtection/cenc:pssh", NamespaceManager))
		{
			if (!matchesScheme(psshEle, protectionSystemId))
				continue;

			var cp = psshEle.Parent;
			var adaptationSet = cp?.Parent;
			var defaultKid = cp?.Attribute(XName.Get("default_KID", CencNamespace))?.Value;
			var adaptationId = adaptationSet?.Attribute(XName.Get("id"))?.Value;
			var contentType = adaptationSet?.Attribute(XName.Get("contentType"))?.Value;
			var mimeType = adaptationSet?.Attribute(XName.Get("mimeType"))?.Value;
			var codecs = adaptationSet?.Elements(XName.Get("Representation", MpegDashNamespace))
				.Select(r => r.Attribute(XName.Get("codecs"))?.Value)
				.Where(c => !string.IsNullOrEmpty(c))
				.Distinct()
				.ToArray();

			var psshStr = psshEle.Value?.Trim() ?? string.Empty;
			results.Add(
				$"AdaptationSet[id={adaptationId ?? "?"},contentType={contentType ?? "?"},mimeType={mimeType ?? "?"},codecs={string.Join(',', codecs ?? [])},default_KID={defaultKid ?? "?"}] pssh={psshStr}");
		}
		return results;
	}
}
