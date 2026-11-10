using Hl7.Fhir.Model;

namespace PatientHealthRecordsEPJ.Mapper.Fhir;

public class FhirReferenceIndex
{
	private readonly Dictionary<string, Resource> _resources = new();

	public FhirReferenceIndex(IEnumerable<(Resource Resource, string? FullUrl)> entries)
	{
		foreach (var (resource, fullUrl) in entries)
		{
			if (!string.IsNullOrEmpty(fullUrl)) _resources[fullUrl] = resource;
			if (!string.IsNullOrEmpty(resource.Id)) _resources[$"{resource.TypeName}/{resource.Id}"] = resource;
		}
	}

	public Resource? Resolve(ResourceReference? reference)
	{
		var key = reference?.Reference;
		if (string.IsNullOrEmpty(key)) return null;
		if (_resources.TryGetValue(key, out var resource)) return resource;

		// Absolute references (http://server/fhir/Patient/123) resolve by their trailing Type/id.
		var parts = key.Split('/');
		return parts.Length >= 2 && _resources.TryGetValue($"{parts[^2]}/{parts[^1]}", out resource) ? resource : null;
	}

	public string? Display(ResourceReference? reference)
	{
		if (reference == null) return null;
		if (!string.IsNullOrWhiteSpace(reference.Display)) return reference.Display;
		return Resolve(reference) is { } resource ? FhirSectionRowMapper.Title(resource, this) : null;
	}
}
