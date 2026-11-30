namespace FHIRAPI.Models.Fhir;

/// <summary>
/// FHIR Narrative: the human-readable summary of a resource (DomainResource.text).
/// Without it the validator gives the best-practice warning dom-6 ("A resource should have narrative").
/// </summary>
public class Narrative
{
    /// <summary>generated | extensions | additional | empty. "generated" = made only from the resource's data.</summary>
    // R4: Narrative.status 1..1 - required
    public string Status { get; set; } = "generated";

    /// <summary>
    /// The XHTML content. Must be one &lt;div&gt; with xmlns="http://www.w3.org/1999/xhtml",
    /// and every value in it must be HTML-encoded.
    /// </summary>
    // R4: Narrative.div 1..1 - required
    public string Div { get; set; } = string.Empty;
}
