using System.Text;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>
/// Oprava: platné XMP s historií úprav z Photoshopu (atribut <c>stEvt:changed="/"</c>) vyvolá v ImageMagicku
/// varování jeho zjednodušeného XML parseru. Obrázek se kvůli němu nesmí odmítnout jako poškozený.
/// Metadata jsou smyšlená.
/// </summary>
internal static class XmpWarningTests
{
    private const string HistoryXmp =
        "<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?> <x:xmpmeta xmlns:x=\"adobe:ns:meta/\"> " +
        "<rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"> <rdf:Description rdf:about=\"\" " +
        "xmlns:xmpMM=\"http://ns.adobe.com/xap/1.0/mm/\" xmlns:stEvt=\"http://ns.adobe.com/xap/1.0/sType/ResourceEvent#\" " +
        "xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\" xmp:CreatorTool=\"Smyšlený editor 1.0\"> <xmpMM:History> <rdf:Seq> " +
        "<rdf:li stEvt:action=\"saved\" stEvt:when=\"2026-11-26T19:15:17+01:00\" stEvt:softwareAgent=\"Smyšlený editor 1.0\" stEvt:changed=\"/\"/> " +
        "</rdf:Seq> </xmpMM:History> </rdf:Description> </rdf:RDF> </x:xmpmeta> <?xpacket end=\"r\"?>";

    private static byte[] Itxt(string text) =>
        [.. Encoding.ASCII.GetBytes("XML:com.adobe.xmp"), 0, 0, 0, 0, 0, .. Encoding.UTF8.GetBytes(text)];

    private static MemoryStream Png(string xmp) =>
        BoundaryTests.InsertPng(System.IO.File.ReadAllBytes(FilePath("input.Png")), "iTXt", Itxt(xmp));

    internal static async Task Run(Suite suite)
    {
        await suite.Run("XMP fix: fixture reproduces the native xml-tree warning", () =>
        {
            using var input = Png(HistoryXmp);
            var warnings = new List<string>();
            using var image = new MagickImage();
            image.Warning += (_, warning) => warnings.Add(warning.Message);
            image.Read(input, new MagickReadSettings { Format = MagickFormat.Png });
            Require(warnings.Count == 1 && NativeWarnings.IsXmpParser(warnings[0]), "Expected one xml-tree warning: " + string.Join(" | ", warnings));
            return Task.CompletedTask;
        });
        await suite.Run("XMP fix: Photoshop history XMP does not fail inspection or original validation", async () =>
        {
            using (var input = Png(HistoryXmp))
            {
                var result = await Processor.InspectAsync(input);
                Require(result.Error is null && result.Image is { Format: ImageFileFormat.Png }, result.ToString());
            }
            using (var input = Png(HistoryXmp))
            {
                var original = await Processor.ValidateRasterOriginalAsync(input);
                Require(original.Error is null && original.Image is { Format: OriginalImageFormat.Png, Validation: OriginalValidationLevel.PixelData }, original.ToString());
            }
        });
        await suite.Run("XMP fix: conversion removes the metadata by default", async () =>
        {
            using var input = Png(HistoryXmp);
            using var output = new MemoryStream();
            var result = await Processor.ConvertAsync(input, output, new() { Format = ImageFileFormat.Jpeg });
            Require(result.Error is null && output.Length > 0, result.ToString());
            output.Position = 0;
            using var decoded = new MagickImage(output);
            Require(decoded.GetXmpProfile() is null, "XMP must be removed");
        });
        await suite.Run("XMP fix: preserved XMP is re-read by the .NET parser and kept", async () =>
        {
            using var input = Png(HistoryXmp);
            using var output = new MemoryStream();
            var result = await Processor.ConvertAsync(input, output, new() { Format = ImageFileFormat.Png, Metadata = ImageMetadataMode.Preserve, PreserveGps = true });
            Require(result.Error is null, result.ToString());
            output.Position = 0;
            using var decoded = new MagickImage(output);
            string xmp = Encoding.UTF8.GetString(decoded.GetXmpProfile()!.ToByteArray());
            Require(xmp.Contains("History", StringComparison.Ordinal) && xmp.Contains("Smyšlený editor", StringComparison.Ordinal), xmp);
        });
        await suite.Run("XMP fix: truly malformed XMP is still refused when it would be preserved", async () =>
        {
            using var input = Png("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF><neuzavřený></x:xmpmeta>");
            using var output = new MemoryStream();
            var result = await Processor.ConvertAsync(input, output, new() { Format = ImageFileFormat.Png, Metadata = ImageMetadataMode.Preserve, PreserveGps = true });
            Require(result.Error?.Code == ImageErrorCode.InvalidImage && output.Length == 0, result.ToString());
        });
        await suite.Run("XMP fix: only xml-tree warnings are ignored", () =>
        {
            Require(NativeWarnings.IsXmpParser("ParseError missing > @ warning/xml-tree.c/NewXMLTree/1808"));
            foreach (string message in new[] { "CorruptImageWarning: Extra compressed data @ warning/png.c/MagickPNGWarningHandler/1526",
                         "iCCP: known incorrect sRGB profile @ warning/png.c/MagickPNGWarningHandler/1526", "xml-tree.c", "", null! })
                Require(!NativeWarnings.IsXmpParser(message), "Must stay fatal: " + message);
            return Task.CompletedTask;
        });
    }
}
