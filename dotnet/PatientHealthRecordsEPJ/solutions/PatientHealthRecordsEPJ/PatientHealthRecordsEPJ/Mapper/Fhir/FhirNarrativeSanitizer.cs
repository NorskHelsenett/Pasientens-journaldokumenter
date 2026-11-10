using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PatientHealthRecordsEPJ.Mapper.Fhir;

// FHIR narrative is XHTML from an external source and ends up in Html.Raw, so it is rebuilt from an
// allowlist: unknown elements are unwrapped (their text kept), and every attribute except
// colspan/rowspan is dropped, which removes event handlers, styles and links.
public static class FhirNarrativeSanitizer
{
	private static readonly HashSet<string> AllowedElements =
	[
		"div", "p", "br", "hr", "span", "b", "strong", "i", "em", "u", "sub", "sup", "small", "pre", "code", "blockquote",
		"ul", "ol", "li", "dl", "dt", "dd",
		"table", "caption", "thead", "tbody", "tfoot", "tr", "th", "td",
		"h1", "h2", "h3", "h4", "h5", "h6",
	];

	private static readonly HashSet<string> DroppedWithContent = ["script", "style", "iframe", "object", "embed", "template"];

	private static readonly HashSet<string> VoidElements = ["br", "hr"];

	private static readonly HashSet<string> AllowedAttributes = ["colspan", "rowspan"];

	public static string? Sanitize(string? xhtml)
	{
		if (string.IsNullOrWhiteSpace(xhtml)) return null;

		XElement root;
		try
		{
			// No DTDs and no resolver: Program.cs enables Switch.System.Xml.AllowDefaultResolver for the CDA pipeline.
			var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
			using var reader = XmlReader.Create(new StringReader(xhtml), settings);
			root = XElement.Load(reader);
		}
		catch (XmlException)
		{
			var text = Regex.Replace(xhtml, "<[^>]*>", " ").Trim();
			return text.Length == 0 ? null : WebUtility.HtmlEncode(text);
		}

		var html = new StringBuilder();
		foreach (var node in root.Nodes())
		{
			Write(node, html);
		}

		var result = html.ToString().Trim();
		return result.Length == 0 ? null : result;
	}

	private static void Write(XNode node, StringBuilder html)
	{
		if (node is XText text)
		{
			html.Append(WebUtility.HtmlEncode(text.Value));
			return;
		}

		if (node is not XElement element) return;

		var name = element.Name.LocalName.ToLowerInvariant();
		if (DroppedWithContent.Contains(name)) return;

		if (!AllowedElements.Contains(name))
		{
			foreach (var child in element.Nodes()) Write(child, html);
			return;
		}

		html.Append('<').Append(name);
		foreach (var attribute in element.Attributes())
		{
			var attributeName = attribute.Name.LocalName.ToLowerInvariant();
			if (AllowedAttributes.Contains(attributeName) && int.TryParse(attribute.Value, out var span) && span is > 0 and < 100)
			{
				html.Append(' ').Append(attributeName).Append("=\"").Append(span).Append('"');
			}
		}
		html.Append('>');

		if (VoidElements.Contains(name)) return;

		foreach (var child in element.Nodes()) Write(child, html);
		html.Append("</").Append(name).Append('>');
	}
}
