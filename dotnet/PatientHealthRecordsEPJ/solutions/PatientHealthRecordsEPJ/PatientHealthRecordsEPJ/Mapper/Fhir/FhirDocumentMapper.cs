using Hl7.Fhir.Model;
using PatientHealthRecordsEPJ.Models.Fhir;
using static PatientHealthRecordsEPJ.Mapper.Fhir.FhirMapperHelpers;

namespace PatientHealthRecordsEPJ.Mapper.Fhir;

public static class FhirDocumentMapper
{
	public static FhirDocumentViewModel Build(Resource root)
	{
		var bundle = root as Bundle;
		List<(Resource Resource, string? FullUrl)> entries = bundle != null
			? bundle.Entry.Where(e => e.Resource != null).Select(e => (e.Resource!, (string?)e.FullUrl)).ToList()
			: [(root, null)];

		var index = new FhirReferenceIndex(entries);
		var composition = entries.Select(e => e.Resource).OfType<Composition>().FirstOrDefault();
		var bundleTimestamp = PrimitiveText(bundle?.TimestampElement);

		var model = new FhirDocumentViewModel
		{
			IsTestData = HasTestTag(bundle) || entries.Any(e => HasTestTag(e.Resource)),
			FooterId = bundle != null ? $"Bundle id: {N(bundle.Id) ?? "—"}" : $"Ressurs-id: {N(root.Id) ?? "—"}",
			ResourceCount = entries.Count,
			Profiles = JoinOrNull(", ", bundle?.Meta?.Profile ?? []),
		};

		Patient? patient;
		string? author = null, custodian = null, documentDate;

		if (composition != null)
		{
			patient = index.Resolve(composition.Subject) as Patient;
			author = index.Display(composition.Author.FirstOrDefault());
			custodian = index.Display(composition.Custodian);

			var typeText = Text(composition.Type);
			model.Title = N(composition.Title) ?? typeText ?? "Dokument";
			model.SubTitle = N(Join(" · ", typeText, CodingLabel(composition.Type?.Coding.FirstOrDefault())));
			documentDate = N(composition.Date) ?? bundleTimestamp;

			model.Sections = composition.Section.Select(section => new FhirSectionViewModel
			{
				Title = N(section.Title) ?? Text(section.Code) ?? "Seksjon",
				EmptyReason = Text(section.EmptyReason),
				NarrativeHtml = section.Entry.Count == 0 ? FhirNarrativeSanitizer.Sanitize(section.Text?.Div) : null,
				Rows = section.Entry.Select(reference => index.Resolve(reference) is { } resource
					? FhirSectionRowMapper.Map(resource, index)
					: FhirSectionRowMapper.Unresolved(reference)).ToList(),
			}).ToList();

			var orphans = FindUnreferenced(entries, composition);
			if (orphans.Count > 0)
			{
				model.Sections.Add(new FhirSectionViewModel
				{
					Title = "Ikke oppført i noen seksjon",
					Note = "Disse ressursene finnes i Bundle-en, men ingen seksjon i Composition eller annen ressurs refererer til dem.",
					Rows = orphans.Select(resource => FhirSectionRowMapper.Map(resource, index)).ToList(),
				});
			}
		}
		else
		{
			patient = root as Patient ?? entries.Select(e => e.Resource).OfType<Patient>().FirstOrDefault();

			model.Title = bundle != null ? "FHIR Bundle" : $"{root.TypeName}-ressurs";
			model.SubTitle = bundle != null
				? $"{entries.Count} ressurs(er) · fant ingen Composition — gruppert etter type"
				: "Enkeltressurs, vist alene";
			documentDate = bundleTimestamp;

			model.Sections = entries
				.Select(e => e.Resource)
				.Where(resource => resource != patient)
				.GroupBy(resource => resource.TypeName)
				.OrderBy(group => group.Key, StringComparer.Ordinal)
				.Select(group => new FhirSectionViewModel
				{
					Title = group.Key + (group.Count() == 1 ? "" : "s"),
					Rows = group.Select(resource => FhirSectionRowMapper.Map(resource, index)).ToList(),
				}).ToList();
		}

		if (patient != null)
		{
			var demographics = Join(" · ",
				Name(patient.Name.FirstOrDefault()),
				PrimitiveText(patient.GenderElement),
				N(patient.BirthDate) is { } birthDate ? $"f. {birthDate}" : null);

			var identifiers = JoinOrNull("; ", patient.Identifier.Select(identifier =>
				Join(" ", identifier.Value, Text(identifier.Type) is { } type ? $"({type})" : null)));

			AddField(model, "Pasient", demographics);
			AddField(model, "Identifikator", identifiers);
			AddField(model, "Adresse", Address(patient.Address.FirstOrDefault()));
		}

		AddField(model, "Forfatter", author);
		AddField(model, "Ansvarlig", custodian);
		AddField(model, "Dokumentdato", documentDate);

		return model;
	}

	private static void AddField(FhirDocumentViewModel model, string label, string? value)
	{
		if (N(value) is { } v) model.IdentityFields.Add(new FhirFieldViewModel(label, v));
	}

	// Resources in the Bundle that neither a Composition section nor any other resource refers to.
	private static List<Resource> FindUnreferenced(List<(Resource Resource, string? FullUrl)> entries, Composition composition)
	{
		var referenced = new HashSet<string>();
		foreach (var (resource, _) in entries)
		{
			CollectReferences(resource, referenced);
		}

		return entries
			.Where(e => e.Resource != composition && !IsReferenced(e.Resource, e.FullUrl, referenced))
			.Select(e => e.Resource)
			.ToList();
	}

	private static bool IsReferenced(Resource resource, string? fullUrl, HashSet<string> referenced)
	{
		if (fullUrl != null && referenced.Contains(fullUrl)) return true;
		if (string.IsNullOrEmpty(resource.Id)) return false;

		var local = $"{resource.TypeName}/{resource.Id}";
		return referenced.Contains(local) || referenced.Any(r => r.EndsWith("/" + local, StringComparison.Ordinal));
	}

	private static void CollectReferences(Base node, HashSet<string> referenced)
	{
		if (node is ResourceReference { Reference: { Length: > 0 } reference })
		{
			referenced.Add(reference);
		}

		foreach (var (name, value) in node.EnumerateElements())
		{
			if (name == "text") continue;

			if (value is Base child)
			{
				CollectReferences(child, referenced);
			}
			else if (value is IEnumerable<Base> children)
			{
				foreach (var item in children) CollectReferences(item, referenced);
			}
		}
	}
}
