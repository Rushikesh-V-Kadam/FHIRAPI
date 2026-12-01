using System.Net;
using System.Text;
using FHIRAPI.Models.Fhir;

namespace FHIRAPI.Helpers;

/// <summary>
/// Builds a simple generated narrative (DomainResource.text) from a title and "label: value" lines.
/// Without a narrative the validator gives the best-practice warning dom-6 ("A resource should have narrative").
/// Every value is HTML-encoded, so text such as "A &amp; B" keeps the XHTML valid.
/// </summary>
public static class NarrativeBuilder
{
    /// <summary>
    /// Creates a narrative with the title in bold and one paragraph per line that has a value.
    /// lines holds pairs: label, value, label, value ... A pair whose value is empty is left out.
    /// </summary>
    public static Narrative Create(string title, params string?[] lines)
    {
        StringBuilder html = new StringBuilder();
        html.Append("<div xmlns=\"http://www.w3.org/1999/xhtml\">");
        html.Append("<p><b>").Append(WebUtility.HtmlEncode(title)).Append("</b></p>");

        for (int index = 0; index + 1 < lines.Length; index += 2)
        {
            string? label = lines[index];
            string? value = lines[index + 1];
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }
            html.Append("<p>");
            if (!string.IsNullOrWhiteSpace(label))
            {
                html.Append(WebUtility.HtmlEncode(label)).Append(": ");
            }
            html.Append(WebUtility.HtmlEncode(value.Trim())).Append("</p>");
        }

        html.Append("</div>");
        Narrative narrative = new Narrative();
        narrative.Status = "generated";
        narrative.Div = html.ToString();
        return narrative;
    }
}
