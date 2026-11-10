using Hl7.Fhir.Model;
using PatientHealthRecordsEPJ.Models.Fhir;
using static PatientHealthRecordsEPJ.Mapper.Fhir.FhirMapperHelpers;

namespace PatientHealthRecordsEPJ.Mapper.Fhir;

public static class FhirSectionRowMapper
{
	private static readonly string[] DateElements =
		["onset", "effective", "performed", "occurrence", "recordedDate", "date", "dateTime", "authoredOn", "timing", "period"];

	public static FhirSectionRowViewModel Unresolved(ResourceReference reference) => new()
	{
		IsResolved = false,
		Title = N(reference.Display) ?? N(reference.Reference) ?? "Uløst referanse",
	};

	public static FhirSectionRowViewModel Map(Resource resource, FhirReferenceIndex index)
	{
		var elements = Elements(resource);

		return new FhirSectionRowViewModel
		{
			Title = Title(resource, index) ?? resource.TypeName,
			Detail = Detail(resource, index),
			Code = Coded(PrimaryCode(resource, elements, index)),
			Status = Status(elements),
			Date = Date(elements),
		};
	}

	public static string? Title(Resource resource, FhirReferenceIndex index) => resource switch
	{
		Patient patient => Name(patient.Name.FirstOrDefault()) ?? resource.TypeName,
		RelatedPerson person => Name(person.Name.FirstOrDefault()) ?? resource.TypeName,
		Practitioner practitioner => PractitionerTitle(practitioner),
		PractitionerRole role => PractitionerRoleTitle(role, index),
		Organization organization => N(organization.Name) ?? resource.TypeName,
		Medication medication => Text(medication.Code) ?? "Legemiddel",
		CarePlan carePlan => CarePlanTitle(carePlan),
		Consent consent => ConsentTitle(consent),
		AllergyIntolerance allergy => Text(allergy.Code) ?? "Allergi / intoleranse",
		Condition condition => Text(condition.Code) ?? "Tilstand",
		MedicationStatement statement => MedicationTitle(statement.Medication, index),
		MedicationRequest request => MedicationTitle(request.Medication, index),
		Procedure procedure => Text(procedure.Code) ?? "Prosedyre",
		Immunization immunization => Text(immunization.VaccineCode) ?? "Vaksine",
		Device device => N(device.DeviceName.FirstOrDefault()?.Name) ?? Text(device.Type) ?? "Utstyr",
		DeviceUseStatement use => index.Display(use.Device) ?? "Bruk av utstyr",
		Observation observation => Text(observation.Code) ?? "Observasjon",
		_ => DefaultTitle(resource),
	};

	private static string? Detail(Resource resource, FhirReferenceIndex index) => resource switch
	{
		AllergyIntolerance allergy => AllergyDetail(allergy),
		MedicationStatement statement => MedicationDetail(statement.Medication, statement.Dosage.FirstOrDefault(), statement.ReasonReference, statement.ReasonCode, index),
		MedicationRequest request => MedicationDetail(request.Medication, request.DosageInstruction.FirstOrDefault(), request.ReasonReference, request.ReasonCode, index),
		Immunization immunization => JoinOrNull(" · ", [N(immunization.LotNumber) is { } lot ? $"Lot {lot}" : null, Text(immunization.Route)]),
		CarePlan carePlan => CarePlanDetail(carePlan, index),
		DiagnosticReport report => DiagnosticReportDetail(report, index),
		Procedure procedure => ProcedureDetail(procedure, index),
		DeviceUseStatement use => DeviceUseDetail(use, index),
		Observation observation => ObservationDetail(observation, index),
		_ => null,
	};

	private static CodeableConcept? PrimaryCode(Resource resource, Dictionary<string, object> elements, FhirReferenceIndex index)
	{
		switch (resource)
		{
			case MedicationStatement statement:
				return MedicationCode(statement.Medication, index);
			case MedicationRequest request:
				return MedicationCode(request.Medication, index);
			case DeviceUseStatement use:
				return (index.Resolve(use.Device) as Device)?.Type;
			case CarePlan carePlan:
				return carePlan.Activity.FirstOrDefault()?.Detail?.Code;
			case Consent consent:
				return consent.Provision?.Code.FirstOrDefault();
			case Immunization immunization:
				return immunization.VaccineCode;
		}

		return FirstCodeableConcept(elements.GetValueOrDefault("code")) ?? FirstCodeableConcept(elements.GetValueOrDefault("type"));
	}

	private static FhirStatusViewModel? Status(Dictionary<string, object> elements)
	{
		if (PrimitiveText(elements.GetValueOrDefault("criticality")) is { } criticality) return Criticality(criticality);
		if (elements.GetValueOrDefault("clinicalStatus") is CodeableConcept clinicalStatus) return FhirMapperHelpers.Status(Text(clinicalStatus));
		return FhirMapperHelpers.Status(PrimitiveText(elements.GetValueOrDefault("status")));
	}

	private static string? Date(Dictionary<string, object> elements)
	{
		string? start = null, end = null;
		foreach (var name in DateElements)
		{
			(start, end) = DateOf(elements.GetValueOrDefault(name));
			if (start != null || end != null) break;
		}

		var (abatementStart, abatementEnd) = DateOf(elements.GetValueOrDefault("abatement"));
		end = abatementEnd ?? abatementStart ?? end;

		return DateRange(start, end);
	}

	private static string DefaultTitle(Resource resource)
	{
		var elements = Elements(resource);
		return Text(FirstCodeableConcept(elements.GetValueOrDefault("code")))
			?? Text(FirstCodeableConcept(elements.GetValueOrDefault("type")))
			?? (string.IsNullOrEmpty(resource.Id) ? resource.TypeName : $"{resource.TypeName} / {resource.Id}");
	}

	private static string PractitionerTitle(Practitioner practitioner)
	{
		var name = practitioner.Name.FirstOrDefault();
		var fullName = Name(name);
		return fullName == null ? practitioner.TypeName : Join(" ", string.Join(" ", name!.Prefix ?? []), fullName);
	}

	private static string PractitionerRoleTitle(PractitionerRole role, FhirReferenceIndex index)
	{
		var who = index.Display(role.Practitioner);
		var where = index.Display(role.Organization);
		var what = Text(role.Code.FirstOrDefault());

		return (who ?? what ?? role.TypeName)
			+ (who != null && what != null ? $" ({what})" : "")
			+ (where != null ? $" ved {where}" : "");
	}

	private static string CarePlanTitle(CarePlan carePlan)
	{
		var detail = carePlan.Activity.FirstOrDefault()?.Detail;
		return N(carePlan.Title)
			?? N(detail?.Description) ?? Text(detail?.Code)
			?? N(carePlan.Description)
			?? Text(carePlan.Category.FirstOrDefault())
			?? "Behandlingsplan";
	}

	private static string ConsentTitle(Consent consent)
	{
		var category = Text(consent.Category.FirstOrDefault()) ?? "Samtykke";
		var provision = consent.Provision;
		var codes = JoinOrNull(", ", provision?.Code.Select(Text) ?? []);
		if (codes == null) return category;

		var verb = PrimitiveText(provision!.TypeElement) switch
		{
			"deny" => "avslår ",
			"permit" => "samtykker til ",
			_ => "",
		};
		return $"{category}: {verb}{codes}";
	}

	private static string MedicationTitle(DataType? medication, FhirReferenceIndex index) => medication switch
	{
		CodeableConcept concept => Text(concept),
		ResourceReference reference => N(reference.Display) ?? Text((index.Resolve(reference) as Medication)?.Code),
		_ => null,
	} ?? "Legemiddel";

	private static CodeableConcept? MedicationCode(DataType? medication, FhirReferenceIndex index) => medication switch
	{
		ResourceReference reference => (index.Resolve(reference) as Medication)?.Code,
		CodeableConcept concept => concept,
		_ => null,
	};

	private static string? AllergyDetail(AllergyIntolerance allergy)
	{
		var kind = N(Join(" · ", Cap(PrimitiveText(allergy.TypeElement)), string.Join(", ", allergy.CategoryElement.Select(PrimitiveText).Where(c => c != null))));
		var reactions = JoinOrNull("; ", allergy.Reaction.Select(reaction =>
			Join(" ", string.Join(", ", reaction.Manifestation.Select(Text).Where(t => t != null)),
				PrimitiveText(reaction.SeverityElement) is { } severity ? $"({severity})" : null)));

		return JoinOrNull(" · ", [kind, reactions != null ? $"Reaksjon: {reactions}" : null]);
	}

	private static string? MedicationDetail(DataType? medication, Dosage? dosage, List<ResourceReference> reasonReferences, List<CodeableConcept> reasonCodes, FhirReferenceIndex index)
	{
		var form = medication is ResourceReference reference ? Text((index.Resolve(reference) as Medication)?.Form) : null;
		var reason = reasonReferences.Count > 0 ? index.Display(reasonReferences[0]) : Text(reasonCodes.FirstOrDefault());

		return JoinOrNull(" · ", [form, N(dosage?.Text), reason != null ? $"for {reason}" : null]);
	}

	private static string? CarePlanDetail(CarePlan carePlan, FhirReferenceIndex index)
	{
		var reasons = new List<string?>();
		foreach (var detail in carePlan.Activity.Select(a => a.Detail).Where(d => d != null))
		{
			reasons.AddRange(detail!.ReasonCode.Select(Text));
			reasons.AddRange(detail.ReasonReference.Select(index.Display));
		}
		reasons.AddRange(carePlan.Addresses.Select(index.Display));

		var distinct = reasons.Where(r => r != null).Distinct().ToList();
		return distinct.Count > 0 ? $"for {string.Join(", ", distinct)}" : null;
	}

	private static string? DiagnosticReportDetail(DiagnosticReport report, FhirReferenceIndex index)
	{
		var results = report.Result.Select(reference =>
		{
			var resource = index.Resolve(reference);
			if (resource == null) return index.Display(reference);
			var value = (resource as Observation)?.Value is { } v ? FhirMapperHelpers.Value(v) : null;
			return (Title(resource, index) ?? "Resultat") + (value != null ? $": {value}" : "");
		});

		return JoinOrNull(" · ", results.Prepend(N(report.Conclusion)));
	}

	private static string? ProcedureDetail(Procedure procedure, FhirReferenceIndex index)
	{
		var performer = index.Display(procedure.Performer.FirstOrDefault()?.Actor);
		return JoinOrNull(" · ", [performer != null ? $"utført av {performer}" : null, Text(procedure.Outcome)]);
	}

	private static string? DeviceUseDetail(DeviceUseStatement use, FhirReferenceIndex index)
	{
		var reason = use.ReasonReference.Count > 0 ? index.Display(use.ReasonReference[0]) : null;
		var udi = N((index.Resolve(use.Device) as Device)?.UdiCarrier.FirstOrDefault()?.DeviceIdentifier);

		return JoinOrNull(" · ", [reason != null ? $"for {reason}" : null, udi != null ? $"UDI {udi}" : null]);
	}

	private static string? ObservationDetail(Observation observation, FhirReferenceIndex index)
	{
		var value = FhirMapperHelpers.Value(observation.Value);
		var range = ReferenceRange(observation.ReferenceRange);
		if (value != null && range != null) value += $" (ref {range})";

		var components = observation.Component.Select(component =>
		{
			var name = Text(component.Code);
			var componentValue = FhirMapperHelpers.Value(component.Value);
			return name != null ? name + (componentValue != null ? $": {componentValue}" : "") : componentValue;
		});

		var members = observation.HasMember.Select(reference =>
		{
			var member = index.Resolve(reference);
			if (member == null) return null;
			var memberValue = (member as Observation)?.Value is { } v ? FhirMapperHelpers.Value(v) : null;
			return (Title(member, index) ?? "Relatert observasjon") + (memberValue != null ? $": {memberValue}" : "");
		});

		return JoinOrNull(" · ",
			new[] { value != null ? $"Resultat: {value}" : null, Text(observation.Interpretation.FirstOrDefault()) }
				.Concat(components)
				.Concat(members));
	}
}
