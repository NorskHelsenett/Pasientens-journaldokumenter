using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ImageMagick;

namespace PatientHealthRecordsEPJ.ImageConversion;

public static class ImageBase64Converter
{
	/// <summary>zlib level used when none is given: a balance between size and speed.</summary>
	public const int DefaultPngCompressionLevel = 6;

	/// <summary>zlib level for the smallest PNG output (slowest).</summary>
	public const int MaxPngCompressionLevel = 9;

	/// <summary>
	/// Converts one page of a base64 encoded (multi-page) TIFF to a base64 encoded PNG.
	/// </summary>
	/// <param name="pngCompressionLevel">zlib compression level, 0 (none, fastest) to 9 (smallest, slowest).</param>
	public static string TiffBase64ToPngBase64(
		string tiffBase64,
		int pageIndex = 0,
		int pngCompressionLevel = DefaultPngCompressionLevel)
	{
		if (string.IsNullOrWhiteSpace(tiffBase64))
			throw new ArgumentException("Input is empty.", nameof(tiffBase64));

		using var pages = ReadTiffPages(Convert.FromBase64String(tiffBase64));

		pageIndex = Math.Clamp(pageIndex, 0, pages.Count - 1);

		return ToPngBase64(pages[pageIndex], pngCompressionLevel);
	}

	/// <summary>
	/// Converts every page of a base64 encoded (multi-page) TIFF to base64 encoded PNGs.
	/// </summary>
	/// <param name="pngCompressionLevel">zlib compression level, 0 (none, fastest) to 9 (smallest, slowest).</param>
	public static List<string> TiffBase64ToAllPngPages(string tiffBase64, int pngCompressionLevel = DefaultPngCompressionLevel)
	{
		if (string.IsNullOrWhiteSpace(tiffBase64))
			throw new ArgumentException("Input is empty.", nameof(tiffBase64));

		using var pages = ReadTiffPages(Convert.FromBase64String(tiffBase64));

		var results = new List<string>(pages.Count);
		foreach (var page in pages)
			results.Add(ToPngBase64(page, pngCompressionLevel));

		return results;
	}

	private static MagickImageCollection ReadTiffPages(byte[] tiffBytes)
	{
		// Force the TIFF decoder so the input can never be interpreted as another
		// (potentially unsafe) ImageMagick format such as SVG, MSL or a URL.
		var pages = new MagickImageCollection(tiffBytes, new MagickReadSettings { Format = MagickFormat.Tiff });

		if (pages.Count == 0)
		{
			pages.Dispose();
			throw new InvalidDataException("TIFF has no frames.");
		}

		return pages;
	}

	private static string ToPngBase64(IMagickImage<byte> page, int pngCompressionLevel)
	{
		int level = Math.Clamp(pngCompressionLevel, 0, 9);

		page.Settings.SetDefine(MagickFormat.Png, "compression-level", level.ToString(CultureInfo.InvariantCulture));

		return page.ToBase64(MagickFormat.Png);
	}
}
