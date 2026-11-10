namespace PatientHealthRecordsEPJ.Models.Fhir;

public class FhirDocumentViewModel
{
	public bool IsTestData { get; set; }

	public string Title { get; set; } = "";
	public string? SubTitle { get; set; }

	public List<FhirFieldViewModel> IdentityFields { get; set; } = [];

	public List<FhirSectionViewModel> Sections { get; set; } = [];

	public string FooterId { get; set; } = "";
	public int ResourceCount { get; set; }
	public string? Profiles { get; set; }
}

public record FhirFieldViewModel(string Label, string Value);

public class FhirSectionViewModel
{
	public string Title { get; set; } = "";
	public string? Note { get; set; }
	public string? EmptyReason { get; set; }

	// Sanitized XHTML, only set for sections without entries.
	public string? NarrativeHtml { get; set; }

	public List<FhirSectionRowViewModel> Rows { get; set; } = [];
}

public class FhirSectionRowViewModel
{
	public bool IsResolved { get; set; } = true;
	public string Title { get; set; } = "";
	public string? Detail { get; set; }
	public CodedValueViewModel? Code { get; set; }
	public FhirStatusViewModel? Status { get; set; }
	public string? Date { get; set; }
}

public record FhirStatusViewModel(string Label, string Tone);

public class CodedValueViewModel
{
	public string? Display { get; set; }
	public string? Code { get; set; }
	public string? System { get; set; }
	public string? SystemName { get; set; }

	public string Label => string.Join(" ", new[] { SystemName, Code }.Where(s => !string.IsNullOrEmpty(s)));
}
