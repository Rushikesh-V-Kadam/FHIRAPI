using FHIRAPI.Configuration;
using FHIRAPI.Constants;
using FHIRAPI.Helpers;
using FHIRAPI.Models.Ehr;
using FHIRAPI.Models.Fhir;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text;

namespace FHIRAPI.Mapping;

/// <summary>
/// EHR -> FHIR for administrative data: Patient, Coverage, Practitioner, PractitionerRole, Organization, Location.
/// Registered as a singleton.
/// </summary>
public class AdministrativeMapper
{
    private readonly CodeSystemMapper _codes;
    private readonly FhirServerSettings _settings;

    /// <summary>Created by dependency injection.</summary>
    public AdministrativeMapper(CodeSystemMapper codes, IOptions<FhirServerSettings> settings)
    {
        _codes = codes;
        _settings = settings.Value;
    }

    /// <summary>EHR patient -> US Core Patient (MRN, name, contact, address, race, ethnicity).</summary>
    public Patient ToPatient(EhrPatientDto source)
    {
        var patient = new Patient
        {
            Id = source.PatientId,
            Active = source.Active ?? true,
            Gender = CodeSystemMapper.Gender(source.Gender),
            BirthDate = source.DateOfBirth
        };
        patient.AddProfile(FhirProfiles.Patient);

        if (!string.IsNullOrEmpty(source.Mrn))
        {
            // US Core Patient requires identifier.system (1..1). The MRN system comes from the setting FhirServer:MrnSystem.
            // CLIENT-EHR: when the setting is empty the MRN is sent without a "system" (Identifier.system is 0..1 in
            // FHIR R4), which fails US Core validation. TODO: set FhirServer:MrnSystem to the client's MRN system.
            var mrnIdentifier = new Identifier
            {
                Use = "usual",
                Type = new CodeableConcept(CodeSystems.V2IdentifierType, "MR", "Medical record number"),
                Value = source.Mrn
            };
            if (!string.IsNullOrWhiteSpace(_settings.MrnSystem))
            {
                mrnIdentifier.System = _settings.MrnSystem.Trim();
            }
            patient.Identifier.Add(mrnIdentifier);
        }

        var name = new HumanName { Use = "official", Family = source.LastName };
        AddIfPresent(name.Given, source.FirstName);
        AddIfPresent(name.Given, source.MiddleName);
        patient.Name.Add(name);

        if (!string.IsNullOrEmpty(source.Phone))
            patient.Telecom.Add(new ContactPoint { System = "phone", Value = source.Phone, Use = "home" });
        if (!string.IsNullOrEmpty(source.Email))
            patient.Telecom.Add(new ContactPoint { System = "email", Value = source.Email });

        var address = ToAddress(source.Address);
        if (address != null) patient.Address.Add(address);

        if (source.Race != null) patient.Extension.Add(RaceOrEthnicity(FhirProfiles.UsCoreRace, source.Race));
        if (source.Ethnicity != null) patient.Extension.Add(RaceOrEthnicity(FhirProfiles.UsCoreEthnicity, source.Ethnicity));

        // Human-readable summary, so the validator does not give the best-practice warning dom-6.
        patient.Text = PatientNarrative(patient, source.Mrn);
        return patient;
    }

    /// <summary>
    /// Builds the Patient narrative (Patient.text) from the mapped data: name, MRN, gender and birth date.
    /// Every value is HTML-encoded, so names with characters such as &amp; or &lt; keep the XHTML valid.
    /// </summary>
    private static Narrative PatientNarrative(Patient patient, string? mrn)
    {
        var html = new StringBuilder();
        html.Append("<div xmlns=\"http://www.w3.org/1999/xhtml\">");

        string displayName = string.Empty;
        if (patient.Name.Count > 0)
        {
            HumanName name = patient.Name[0];
            string given = string.Join(" ", name.Given);
            displayName = (given + " " + (name.Family ?? string.Empty)).Trim();
        }
        if (string.IsNullOrEmpty(displayName))
        {
            displayName = "Patient " + (patient.Id ?? string.Empty);
        }
        html.Append("<p><b>").Append(WebUtility.HtmlEncode(displayName)).Append("</b></p>");

        if (!string.IsNullOrEmpty(mrn))
        {
            html.Append("<p>MRN: ").Append(WebUtility.HtmlEncode(mrn)).Append("</p>");
        }
        if (!string.IsNullOrEmpty(patient.Gender))
        {
            html.Append("<p>Gender: ").Append(WebUtility.HtmlEncode(patient.Gender)).Append("</p>");
        }
        if (!string.IsNullOrEmpty(patient.BirthDate))
        {
            html.Append("<p>Birth date: ").Append(WebUtility.HtmlEncode(patient.BirthDate)).Append("</p>");
        }

        html.Append("</div>");
        return new Narrative { Status = "generated", Div = html.ToString() };
    }

    /// <summary>
    /// EHR insurance -> CRD Coverage (member id, payer id, plan, group, period).
    /// Coverage.id is the EHR's coverage id (unique in the EHR). The policy number (member id) is optional.
    /// </summary>
    public Coverage ToCoverage(EhrInsuranceDto source)
    {
        var coverage = new Coverage
        {
            // CLIENT-EHR: the client's own unique coverage id
            Id = string.IsNullOrWhiteSpace(source.CoverageId) ? null : source.CoverageId.Trim(),
            Status = string.IsNullOrEmpty(source.Status) ? "active" : source.Status.ToLowerInvariant(),
            SubscriberId = string.IsNullOrWhiteSpace(source.MemberId) ? null : source.MemberId,
            Beneficiary = new ResourceReference("Patient", source.PatientId),
            Relationship = CodeSystemMapper.Relationship(source.RelationshipToSubscriber),
            Type = string.IsNullOrEmpty(source.CoverageType) ? null : new CodeableConcept(CodeSystems.ActCode, source.CoverageType)
        };
        coverage.AddProfile(FhirProfiles.CrdCoverage);

        if (source.EffectiveDate != null || source.TerminationDate != null)
            coverage.Period = new Period { Start = source.EffectiveDate, End = source.TerminationDate };

        // Member id (identifier of type MB), sent without a "system" (payers do not give one; Identifier.system is 0..1).
        // An insurance without member id gets no identifier (an identifier without value is not valid FHIR).
        if (!string.IsNullOrWhiteSpace(source.MemberId))
        {
            var memberIdentifier = new Identifier
            {
                Type = new CodeableConcept(CodeSystems.V2IdentifierType, "MB", "Member Number"),
                Value = source.MemberId
            };
            coverage.Identifier.Add(memberIdentifier);
        }

        // The payer: its name, and the payer id the EHR keeps with the insurance (sent by the Payer Gateway as the
        // payer id in PAS and CDex), sent without a "system". An insurance without payer id gets only the name.
        var payor = new ResourceReference { Display = source.PayerName };
        if (!string.IsNullOrWhiteSpace(source.PayerId))
        {
            payor.Identifier = new Identifier { Value = source.PayerId };
        }
        coverage.Payor.Add(payor);

        if (!string.IsNullOrEmpty(source.PlanId))
        {
            coverage.Class.Add(new CoverageClass
            {
                Type = new CodeableConcept(CodeSystems.CoverageClass, "plan"),
                Value = source.PlanId,
                Name = source.PlanName
            });
        }
        if (!string.IsNullOrEmpty(source.GroupNumber))
        {
            coverage.Class.Add(new CoverageClass
            {
                Type = new CodeableConcept(CodeSystems.CoverageClass, "group"),
                Value = source.GroupNumber
            });
        }
        return coverage;
    }

    /// <summary>EHR practitioner -> US Core Practitioner (NPI + name).</summary>
    public Practitioner ToPractitioner(EhrPractitionerDto source)
    {
        var practitioner = new Practitioner { Id = source.PractitionerId };
        practitioner.AddProfile(FhirProfiles.Practitioner);

        // CLIENT-EHR: the client's EHR has no practitioner id; it finds a practitioner by NPI, so the NPI is the id
        // (GET api/practitioners/{npi}). When the answer has no separate npi field, the id is used as the NPI, but only
        // when it is a valid NPI (10 digits, correct check digit), so an ordinary EHR id is never sent as an NPI.
        string? npi = source.Npi;
        if (string.IsNullOrEmpty(npi) && NpiNumbers.IsValid(source.PractitionerId))
        {
            npi = source.PractitionerId;
        }
        if (!string.IsNullOrEmpty(npi))
        {
            practitioner.Identifier.Add(new Identifier(CodeSystems.Npi, npi));
        }

        // Practitioner.name is 0..* in R4: first / last name when the EHR splits them; else the one-field name of the
        // client's EHR as HumanName.text (not split, so no part is guessed); else no name.
        if (!string.IsNullOrEmpty(source.LastName) || !string.IsNullOrEmpty(source.FirstName))
        {
            var name = new HumanName { Family = source.LastName };
            AddIfPresent(name.Given, source.FirstName);
            practitioner.Name.Add(name);
        }
        else if (!string.IsNullOrWhiteSpace(source.Name))
        {
            // CLIENT-EHR: the client's EHR gives the name in one field.
            practitioner.Name.Add(new HumanName { Text = source.Name.Trim() });
        }
        return practitioner;
    }

    /// <summary>EHR practitioner -> US Core PractitionerRole with id "role-{practitionerId}" (organization + specialty).</summary>
    public PractitionerRole ToPractitionerRole(EhrPractitionerDto source)
    {
        var role = new PractitionerRole
        {
            Id = $"role-{source.PractitionerId}",
            Practitioner = new ResourceReference("Practitioner", source.PractitionerId),
            Organization = string.IsNullOrEmpty(source.OrganizationId) ? null : new ResourceReference("Organization", source.OrganizationId)
        };
        role.AddProfile(FhirProfiles.PractitionerRole);

        var specialty = _codes.Concept(source.Specialty, defaultSystem: "NUCC");
        if (specialty != null) role.Specialty.Add(specialty);
        return role;
    }

    /// <summary>EHR organization -> US Core Organization (NPI first, then tax id).</summary>
    public Organization ToOrganization(EhrOrganizationDto source)
    {
        var organization = new Organization { Id = source.OrganizationId, Active = source.Active ?? true, Name = source.Name };
        organization.AddProfile(FhirProfiles.Organization);

        if (!string.IsNullOrEmpty(source.Npi))
            organization.Identifier.Add(new Identifier(CodeSystems.Npi, source.Npi));
        if (!string.IsNullOrEmpty(source.TaxId))
            organization.Identifier.Add(new Identifier(CodeSystems.TaxId, source.TaxId));
        if (!string.IsNullOrEmpty(source.Phone))
            organization.Telecom.Add(new ContactPoint { System = "phone", Value = source.Phone });

        var address = ToAddress(source.Address);
        if (address != null) organization.Address.Add(address);
        return organization;
    }

    /// <summary>
    /// EHR location -> US Core Location (place-of-service code as the type, the facility NPI as identifier).
    /// managingOrganization is the EHR organization of this location (Organization/{OrganizationID}); the client's
    /// organization API returns that facility's NPI, tax id, name and address, so it is the PAS Claim.provider.
    /// </summary>
    public Location ToLocation(EhrLocationDto source)
    {
        var location = new Location
        {
            Id = source.LocationId,
            Status = "active",
            Name = source.Name,
            Address = ToAddress(source.Address)
        };
        // managingOrganization (0..1): the location's organization, read by the gateway as the PAS requesting facility.
        if (!string.IsNullOrWhiteSpace(source.OrganizationId))
        {
            location.ManagingOrganization = new ResourceReference("Organization", source.OrganizationId);
        }
        location.AddProfile(FhirProfiles.Location);

        if (!string.IsNullOrEmpty(source.Npi))
        {
            location.Identifier.Add(new Identifier(CodeSystems.Npi, source.Npi));
        }

        if (!string.IsNullOrEmpty(source.PlaceOfServiceCode))
            location.Type.Add(new CodeableConcept(CodeSystems.PlaceOfService, source.PlaceOfServiceCode));
        return location;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>EHR address -> FHIR Address, or null.</summary>
    public static Address? ToAddress(EhrAddress? source)
    {
        if (source == null) return null;
        var address = new Address { City = source.City, State = source.State, PostalCode = source.PostalCode, Country = source.Country };
        AddIfPresent(address.Line, source.Line1);
        AddIfPresent(address.Line, source.Line2);
        return address;
    }

    /// <summary>US Core race / ethnicity extension: ombCategory coding + text.</summary>
    private static Extension RaceOrEthnicity(string url, EhrCode code)
    {
        var extension = new Extension { Url = url };
        extension.Children.Add(new Extension
        {
            Url = "ombCategory",
            ValueCoding = new Coding(CodeSystems.OmbRaceEthnicity, code.Code, code.Display)
        });
        extension.Children.Add(new Extension { Url = "text", ValueString = code.Display ?? code.Code });
        return extension;
    }

    /// <summary>Adds the value to the list when it is not empty.</summary>
    private static void AddIfPresent(List<string> list, string? value)
    {
        if (!string.IsNullOrEmpty(value)) list.Add(value);
    }
}
