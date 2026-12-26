namespace AaxDecrypter;

/// <summary>
/// ID3 tag values which replace the tags Audible writes for podcast episodes (issue #1275).
/// A <see langword="null"/> value leaves that tag unchanged.
/// </summary>
/// <param name="Album">Value for the ID3 Album tag (TALB)</param>
/// <param name="Track">Value for the ID3 Track tag (TRCK)</param>
public sealed record PodcastId3Tags(string? Album = null, string? Track = null);