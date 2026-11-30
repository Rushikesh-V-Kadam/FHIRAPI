using System.Text.Json.Serialization;

namespace FHIRAPI.Models.Fhir;

/// <summary>
/// Base class of clinical and administrative resources: adds the narrative (text) and extensions.
/// </summary>
public abstract class DomainResource : Resource
{
    /// <summary>Human-readable summary (FHIR DomainResource.text). Null = not sent.</summary>
    // R4: DomainResource.text 0..1 - optional
    [JsonPropertyOrder(-97)]
    public Narrative? Text { get; set; }

    [JsonPropertyOrder(-95)]
    public List<Extension> Extension { get; set; } = new();
}
