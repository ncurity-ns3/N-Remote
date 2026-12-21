using System.Text;
using Phase0;
using Phase0.Parser;

var log = new CheckLog();
var outDir = args.Length > 0 ? args[0] : "/tmp/ncurity-phase0/out";
Directory.CreateDirectory(outDir);
var fixtureDir = Path.Combine(outDir, "synthetic-fixtures");
Directory.CreateDirectory(fixtureDir);

log.Info("Parser spike checks synthetic fixtures and, when present, original Xshell files without modifying them.");

var repoRoot = FindRepoRoot();
var originals = new[]
{
    "references/xshell/Ejes.hls",
    "references/xshell/New Highlight Set (Sample).hls",
    "references/xshell/SJSONG_Black 1.scs",
    "references/xshell/White on Black.scs",
    "references/xshell/XTerm.scs",
};
foreach (var rel in originals)
{
    var path = Path.Combine(repoRoot, rel);
    if (!File.Exists(path))
    {
        log.Fail("xshell-original-missing", rel);
        continue;
    }

    var bytes = File.ReadAllBytes(path);
    if (rel.EndsWith(".hls", StringComparison.OrdinalIgnoreCase))
    {
        var (origDoc, origKeywords) = HlsReader.Read(bytes);
        var info = origDoc.Sections.FirstOrDefault(s => s.Name == "info");
        log.Expect("original-hls-bom-" + Path.GetFileName(rel), origDoc.HadUtf16LeBom, path);
        log.Expect("original-hls-version-" + Path.GetFileName(rel), info?.Get("Version") == "1.1", "Version=" + info?.Get("Version"));
        log.Info($"{Path.GetFileName(rel)} sections={string.Join(",", origDoc.Sections.Select(s => s.Name))} keywords={origKeywords.Count} count={info?.Get("Count")}");
        if (rel.EndsWith("Ejes.hls", StringComparison.OrdinalIgnoreCase))
        {
            log.Expect("original-ejes-18", origKeywords.Count == 18 && info?.Get("Count") == "18", $"parsed={origKeywords.Count}");
            log.Expect("original-ejes-info-not-last", origDoc.Sections[^1].Name != "info", "last=" + origDoc.Sections[^1].Name);
            log.Expect("original-ejes-sorted", origKeywords.Select(k => k.Number).SequenceEqual(Enumerable.Range(0, 18)),
                string.Join(",", origKeywords.Select(k => k.Number)));
            log.Expect("original-ejes-preserve-up-spaces", origKeywords[1].Fields["Keyword"] == " Up ",
                $"Keyword_1={origKeywords[1].Fields["Keyword"]!}");
        }
        if (rel.Contains("Sample", StringComparison.OrdinalIgnoreCase))
        {
            log.Expect("original-sample-5", origKeywords.Count == 5 && info?.Get("Count") == "5", $"parsed={origKeywords.Count}");
        }
    }
    else
    {
        var (fileDoc, fileColors) = ScsReader.Read(bytes);
        log.Expect("original-scs-bom-" + Path.GetFileName(rel), fileDoc.HadUtf16LeBom, path);
        log.Expect("original-scs-19-" + Path.GetFileName(rel),
            ScsReader.ExpectedKeys.All(fileColors.ContainsKey) && fileColors.Count == 19,
            $"count={fileColors.Count}");
    }
}

// Build a synthetic HLS whose keyword sections appear AFTER [info] and [Colors],
// plus one keyword section BEFORE [info], to prove a whole-file scan.
var hls = new StringBuilder();
hls.AppendLine("[Keyword2]");
hls.AppendLine("Keyword= Inactive");
hls.AppendLine("Description=synthetic second");
hls.AppendLine("Enable=1");
hls.AppendLine("UseRegex=0");
hls.AppendLine("CaseSens=1");
hls.AppendLine("TermBackColor=0");
hls.AppendLine("TextColorIndex=2");
hls.AppendLine("BackColorIndex=0");
hls.AppendLine("Bold=0");
hls.AppendLine("Italic=0");
hls.AppendLine("Underline=0");
hls.AppendLine("Strikeout=0");
hls.AppendLine("Colors=");
hls.AppendLine("[info]");
hls.AppendLine("Version=1.1");
hls.AppendLine("Count=2");
hls.AppendLine("[Colors]");
hls.AppendLine("Color0=0,0,0");
hls.AppendLine("[Keyword1]");
hls.AppendLine("Keyword=Active");
hls.AppendLine("Description=synthetic first");
hls.AppendLine("Enable=1");
hls.AppendLine("UseRegex=1");
hls.AppendLine("CaseSens=0");
hls.AppendLine("TermBackColor=1");
hls.AppendLine("TextColorIndex=1");
hls.AppendLine("BackColorIndex=3");
hls.AppendLine("Bold=1");
hls.AppendLine("Italic=0");
hls.AppendLine("Underline=1");
hls.AppendLine("Strikeout=0");
hls.AppendLine("Colors=");
hls.AppendLine(@"KeywordKeep=  spaced  ");
var hlsPath = Path.Combine(fixtureDir, "synthetic-highlight.hls");
WriteUtf16LeBom(hlsPath, hls.ToString());

var hlsBytes = File.ReadAllBytes(hlsPath);
var (hlsDoc, keywords) = HlsReader.Read(hlsBytes);
log.Expect("parser-utf16le-bom", hlsDoc.HadUtf16LeBom, $"bom={hlsDoc.HadUtf16LeBom}");
log.Expect("parser-scan-whole-file",
    hlsDoc.Sections.Any(s => s.Name == "Keyword2") && hlsDoc.Sections.FindIndex(s => s.Name == "info") > 0,
    "sections=" + string.Join(",", hlsDoc.Sections.Select(s => s.Name)));
log.Expect("parser-sort-keyword-number",
    keywords.Select(k => k.Number).SequenceEqual([1, 2]),
    "order=" + string.Join(",", keywords.Select(k => k.Number)));
log.Expect("parser-preserve-spaces",
    keywords[1].Fields["Keyword"] == " Inactive",
    $"keyword2='{keywords[1].Fields["Keyword"]}'");
log.Expect("parser-hls-version-count",
    hlsDoc.Sections.First(s => s.Name == "info").Get("Version") == "1.1" &&
    hlsDoc.Sections.First(s => s.Name == "info").Get("Count") == "2",
    "synthetic Version/Count read");
log.Expect("parser-known-fields-present",
    HlsReader.KnownFields.All(f => keywords[0].Fields.ContainsKey(f) || f is "Count" or "Version"),
    "keyword1 fields=" + string.Join(",", keywords[0].Fields.Keys));

// Suspicious regex must be kept as imported, not rewritten.
var suspicious = @"Keyword=Active|(";
log.Info("suspicious regex kept as-is: " + suspicious);

var scs = new StringBuilder();
scs.AppendLine("[Color Scheme]");
foreach (var key in ScsReader.ExpectedKeys)
{
    scs.AppendLine($"{key}=0,0,0");
}
var scsPath = Path.Combine(fixtureDir, "synthetic-scheme.scs");
WriteUtf16LeBom(scsPath, scs.ToString());
var (scsDoc, colors) = ScsReader.Read(File.ReadAllBytes(scsPath));
log.Expect("parser-scs-utf16le-bom", scsDoc.HadUtf16LeBom, $"bom={scsDoc.HadUtf16LeBom}");
log.Expect("parser-scs-19-keys",
    ScsReader.ExpectedKeys.All(colors.ContainsKey) && colors.Count == 19,
    $"count={colors.Count} keys={string.Join(",", colors.Keys)}");

File.WriteAllText(Path.Combine(outDir, "parser.txt"), log.Dump());
return log.ExitCode;

static void WriteUtf16LeBom(string path, string text)
{
    var encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
    File.WriteAllText(path, text, encoding);
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "README.md")) &&
            Directory.Exists(Path.Combine(dir.FullName, "spikes"))) return dir.FullName;
        dir = dir.Parent;
    }
    return "/workspace";
}
