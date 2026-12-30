using AssertionHelper;
using FileManager.NamingTemplate;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FileManager.Tests;

[TestClass]
public class LeadingArticlesTests
{
	[TestMethod]
	[DataRow("en", "The Hobbit", "Hobbit", DisplayName = "article_word")]
	[DataRow("en", "the hobbit", "hobbit", DisplayName = "article_is_case_insensitive")]
	[DataRow("EN", "The Hobbit", "Hobbit", DisplayName = "language_code_is_case_insensitive")]
	[DataRow("en-US", "The Hobbit", "Hobbit", DisplayName = "region_code_uses_main_language")]
	[DataRow("en", "Theatre of War", "Theatre of War", DisplayName = "only_whole_words_are_articles")]
	[DataRow("en", "And Then There Were None", "And Then There Were None", DisplayName = "And_is_not_an_article")]
	[DataRow("en", "  The   Hobbit", "Hobbit", DisplayName = "leading_whitespace_is_ignored")]
	[DataRow("en", "The  Hobbit", "Hobbit", DisplayName = "whitespace_after_article_is_ignored")]
	[DataRow("en", "The ", "The ", DisplayName = "article_only_text_keeps_original")]
	[DataRow("fr", "L'Étranger", "Étranger", DisplayName = "elided_article_with_apostrophe")]
	[DataRow("fr", "L’Étranger", "Étranger", DisplayName = "elided_article_with_typographic_apostrophe")]
	[DataRow("it", "Un’amica", "amica", DisplayName = "elided_un_with_typographic_apostrophe")]
	[DataRow("de", "Die Ankunft", "Ankunft", DisplayName = "article_of_book_language")]
	[DataRow("fr", "The Hobbit", "The Hobbit", DisplayName = "english_article_is_not_french")]
	[DataRow("ja", "The Hobbit", "The Hobbit", DisplayName = "language_without_article_list")]
	[DataRow("ja", "  The Hobbit", "The Hobbit", DisplayName = "language_without_article_list_keeps_trimming")]
	[DataRow(null, "The Hobbit", "Hobbit", DisplayName = "unknown_language_falls_back_to_english")]
	[DataRow("", "The Hobbit", "Hobbit", DisplayName = "blank_language_falls_back_to_english")]
	public void StripLeadingArticle(string? languageCode, string? value, string expected)
	{
		LeadingArticles.StripLeadingArticle(value, languageCode).Should().Be(expected);
	}

	[TestMethod]
	public void Empty_text_stays_empty()
	{
		LeadingArticles.StripLeadingArticle(null, "en").Should().Be("");
		LeadingArticles.StripLeadingArticle("", "en").Should().Be("");
	}
}
