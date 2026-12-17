namespace FHIRAPI.Configuration;

/// <summary>
/// On / off switch for API security (appsettings "Authentication").
///   Enabled = true  : every FHIR endpoint needs an Azure Entra ID bearer token, checked with the "AzureAd" section.
///   Enabled = false : no token check at all (the "AzureAd" section is not read). For use until the client has
///                     registered the applications in Entra ID. Keep the API on the internal network while it is off.
/// Read once at startup: restart the API after changing it.
/// </summary>
public class AuthenticationSettings
{
    /// <summary>Name of the appsettings section.</summary>
    public const string SectionName = "Authentication";

    /// <summary>True: Azure Entra ID bearer token required. Default false (no security).</summary>
    public bool Enabled { get; set; } = false;
}
