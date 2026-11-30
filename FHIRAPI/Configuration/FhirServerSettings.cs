namespace FHIRAPI.Configuration;

/// <summary>
/// Settings for the FHIR endpoints (appsettings section "FhirServer").
/// </summary>
public class FhirServerSettings
{
    /// <summary>Name of the appsettings section.</summary>
    public const string SectionName = "FhirServer";

    /// <summary>
    /// Public base URL of the FHIR API, e.g. https://fhir.provider.example/fhir/r4.
    /// Used in Bundle fullUrls and Binary links.
    /// </summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5100/fhir/r4";


    /// <summary>
    /// Identifier system (namespace URI) of the client's medical record numbers, sent as Patient.identifier.system.
    /// US Core Patient requires identifier.system (1..1). Use the client's MRN OID as "urn:oid:&lt;oid&gt;", or a stable URI
    /// the client owns (e.g. https://&lt;client-domain&gt;/fhir/sid/mrn). Empty = the MRN is sent without a system
    /// (valid FHIR R4, but fails US Core validation).
    /// TODO: TEMPORARY - appsettings.json has HL7's example OID urn:oid:2.16.840.1.113883.19.5 only so validation
    /// passes. Replace it with the client's real MRN system before production; it must never change once payers use it
    /// to match patients.
    /// </summary>
    public string MrnSystem { get; set; } = string.Empty;

    /// <summary>Maximum number of matches returned in one search Bundle.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>Base URL without a trailing slash.</summary>
    public string BaseUrl => PublicBaseUrl.TrimEnd('/');
}
