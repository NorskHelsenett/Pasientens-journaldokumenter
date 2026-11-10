using System.Globalization;
using Hl7.Fhir.Model;
using PatientHealthRecordsEPJ.Models.Fhir;

namespace PatientHealthRecordsEPJ.Mapper.Fhir;

public static class FhirMapperHelpers
{
	public const string ActReasonSystem = "http://terminology.hl7.org/CodeSystem/v3-ActReason";

	private static readonly Dictionary<string, string> SystemNames = new()
	{
		["http://loinc.org"] = "LOINC",
		["http://snomed.info/sct"] = "SNOMED CT",
		["http://hl7.org/fhir/sid/icd-10"] = "ICD-10",
		["http://hl7.org/fhir/sid/icd-10-cm"] = "ICD-10-CM",
		["http://hl7.org/fhir/sid/icd-9-cm"] = "ICD-9-CM",
		["http://www.whocc.no/atc"] = "ATC",
		["http://www.nlm.nih.gov/research/umls/rxnorm"] = "RxNorm",
		["http://unitsofmeasure.org"] = "UCUM",
		["http://terminology.hl7.org/CodeSystem/v2-0203"] = "v2-0203",
		[ActReasonSystem] = "v3-ActReason",
	};

	// Status codes across resource types (and their display texts, once spaces become hyphens).
	// success: in effect or done · info: planned, ongoing or historical · warn: needs attention · error: invalid.
	private static readonly Dictionary<string, string> StatusTones = new(StringComparer.OrdinalIgnoreCase)
	{
		["active"] = "success", ["final"] = "success", ["completed"] = "success", ["confirmed"] = "success",
		["current"] = "success", ["finished"] = "success", ["available"] = "success", ["accepted"] = "success",

		["in-progress"] = "info", ["intended"] = "info", ["planned"] = "info", ["proposed"] = "info",
		["requested"] = "info", ["registered"] = "info", ["amended"] = "info", ["corrected"] = "info",
		["appended"] = "info", ["inactive"] = "info", ["resolved"] = "info", ["remission"] = "info",

		["on-hold"] = "warn", ["suspended"] = "warn", ["not-done"] = "warn", ["not-taken"] = "warn",
		["stopped"] = "warn", ["preliminary"] = "warn", ["partial"] = "warn", ["draft"] = "warn",
		["unconfirmed"] = "warn", ["provisional"] = "warn", ["differential"] = "warn", ["recurrence"] = "warn",
		["relapse"] = "warn",

		["cancelled"] = "error", ["entered-in-error"] = "error", ["refuted"] = "error", ["revoked"] = "error",
		["rejected"] = "error",
	};

	public static string? N(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

	public static string Join(string separator, params string?[] parts) =>
		string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p)));

	public static string? JoinOrNull(string separator, IEnumerable<string?> parts) =>
		N(string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p))));

	public static string? Cap(string? s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];


	public static string? Text(CodeableConcept? cc)
	{
		if (cc == null) return null;
		var first = cc.Coding.FirstOrDefault();
		return N(cc.Text) ?? N(first?.Display) ?? N(first?.Code);
	}

	public static CodedValueViewModel? Coded(CodeableConcept? cc) => Coded(cc?.Coding.FirstOrDefault());

	public static CodedValueViewModel? Coded(Coding? coding)
	{
		if (coding == null || (N(coding.Code) == null && N(coding.System) == null)) return null;

		return new CodedValueViewModel
		{
			Display = N(coding.Display),
			Code = N(coding.Code),
			System = N(coding.System),
			SystemName = SystemName(coding.System),
		};
	}

	public static string? CodingLabel(Coding? coding) => N(Coded(coding)?.Label);

	// Short label for a code system; unknown URL systems fall back to their host, OIDs/URNs to nothing
	// (the full system is still available in the coding-details popover).
	private static string? SystemName(string? system)
	{
		if (N(system) == null) return null;
		if (SystemNames.TryGetValue(system!, out var name)) return name;
		if (Uri.TryCreate(system, UriKind.Absolute, out var uri))
		{
			var host = uri.Host;
			return host.Length == 0 ? null : host.StartsWith("www.") ? host[4..] : host;
		}
		return system;
	}

	public static string? Name(HumanName? name)
	{
		if (name == null) return null;
		return N(Join(" ", string.Join(" ", name.Given ?? []), name.Family)) ?? N(name.Text);
	}

	public static string? Address(Address? address)
	{
		if (address == null) return null;
		var street = string.Join(", ", address.Line ?? []);
		var city = Join(" ", address.PostalCode, address.City);
		return N(Join(", ", street, city, address.District, address.State, address.Country));
	}

	// The JSON value of a primitive is its FHIR literal (e.g. "entered-in-error" for a code). EnumUtility can't be
	// used here: it is defined in both Hl7.Fhir.Base 6.8 and Hl7.Fhir.Support 4.3, which are both referenced.
	public static string? PrimitiveText(object? value) =>
		value is PrimitiveType { JsonValue: { } v } ? N(Convert.ToString(v, CultureInfo.InvariantCulture)) : null;

	public static string? Value(DataType? value) => value switch
	{
		Quantity q => N(Join(" ", Number(q), Unit(q))),
		CodeableConcept cc => Text(cc),
		Integer i => i.Value?.ToString(CultureInfo.InvariantCulture),
		FhirDateTime dt => N(dt.Value),
		FhirString s => N(s.Value),
		FhirBoolean b => b.Value is { } v ? (v ? "Ja" : "Nei") : null,
		_ => null,
	};

	public static string? ReferenceRange(IEnumerable<Observation.ReferenceRangeComponent> ranges)
	{
		Quantity? low = null, high = null;
		string? text = null;
		foreach (var range in ranges)
		{
			if (low == null && range.Low?.Value != null) low = range.Low;
			if (high == null && range.High?.Value != null) high = range.High;
			text ??= N(range.Text);
		}

		var bounds = low != null && high != null ? $"{Number(low)}–{Number(high)}"
			: low != null ? $"≥ {Number(low)}"
			: high != null ? $"≤ {Number(high)}"
			: null;

		return bounds == null ? text : Join(" ", bounds, Unit(high) ?? Unit(low));
	}

	private static string? Number(Quantity? q) => q?.Value?.ToString(CultureInfo.InvariantCulture);

	private static string? Unit(Quantity? q) => N(q?.Unit) ?? N(q?.Code);

	public static (string? Start, string? End) DateOf(object? value) => value switch
	{
		FhirDateTime dt => (N(dt.Value), null),
		Date d => (N(d.Value), null),
		FhirString s => (N(s.Value), null),
		Period p => (N(p.Start), N(p.End)),
		Timing { Repeat.Bounds: Period p } => (N(p.Start), N(p.End)),
		_ => (null, null),
	};

	public static string? DateRange(string? start, string? end) =>
		start != null && end != null ? $"{start} – {end}"
		: end != null ? $"til {end}"
		: start;

	public static FhirStatusViewModel? Criticality(string? criticality) => N(criticality) switch
	{
		null => null,
		"high" => new(Cap(criticality)!, "error"),
		"low" => new(Cap(criticality)!, "info"),
		_ => new(Cap(criticality)!, "neutral"),
	};

	public static FhirStatusViewModel? Status(string? status)
	{
		if (N(status) == null) return null;

		var tone = StatusTones.GetValueOrDefault(status!.Trim().Replace(' ', '-'), "neutral");
		return new(Cap(status)!, tone);
	}

	public static bool HasTestTag(Resource? resource) =>
		resource?.Meta?.Tag.Any(t => t.Code == "HTEST" && t.System == ActReasonSystem) == true;

	public static Dictionary<string, object> Elements(Base node)
	{
		var result = new Dictionary<string, object>();
		foreach (var (key, value) in node.EnumerateElements())
		{
			result[key] = value;
		}
		return result;
	}

	public static CodeableConcept? FirstCodeableConcept(object? value) => value switch
	{
		CodeableConcept cc => cc,
		IEnumerable<Base> list => list.OfType<CodeableConcept>().FirstOrDefault(),
		_ => null,
	};
}
