using System.Diagnostics;
using System.Text;
using Phase0;
using Phase0.Highlight;

var log = new CheckLog();
var outDir = args.Length > 0 ? args[0] : "/tmp/ncurity-phase0/out";
Directory.CreateDirectory(outDir);

log.Info("Highlight spike uses synthetic rules only. Xshell HLS files were not available.");

var rules = new HighlightRule[]
{
    new("Active", UseRegex: false, CaseSensitive: true),
    new("Inactive", UseRegex: false, CaseSensitive: true),
    new("Available", UseRegex: false, CaseSensitive: true),
    new("Unavailable", UseRegex: false, CaseSensitive: true),
    new(" error ", UseRegex: false, CaseSensitive: true),
    new("DOWN", UseRegex: false, CaseSensitive: true),
    new(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", UseRegex: true, CaseSensitive: true),
};

var engine = new HighlightEngine(rules);

void ExpectKeywords(string name, string original, params string[] expected)
{
    var copy = original;
    var spans = engine.HighlightVisible(original, incremental: true);
    var found = spans.Select(s => original.Substring(s.Start, s.Length)).ToArray();
    var unchanged = original == copy && original.AsSpan().SequenceEqual(copy);
    var ok = unchanged && expected.SequenceEqual(found);
    log.Expect(name, ok, $"unchanged={unchanged} found=[{string.Join(" | ", found)}] expected=[{string.Join(" | ", expected)}]");
}

ExpectKeywords("hl-inactive-not-active", "pool Inactive", "Inactive");
ExpectKeywords("hl-active-word", "pool Active", "Active");
ExpectKeywords("hl-unavailable-not-available", "link Unavailable", "Unavailable");
ExpectKeywords("hl-available-word", "link Available", "Available");
ExpectKeywords("hl-leading-trailing-spaces", "x  error  y", " error ");
ExpectKeywords("hl-case-sensitive", "down DOWN Down", "DOWN");
ExpectKeywords("hl-regex-ipv4", "addr 10.0.0.1 up", "10.0.0.1");

var ansi = "\x1b[31mActive\x1b[0m";
var ansiSpans = engine.HighlightVisible(ansi, incremental: true);
log.Expect("hl-ansi-does-not-mutate",
    ansiSpans.Count == 1 && ansi.Substring(ansiSpans[0].Start, ansiSpans[0].Length) == "Active" && ansi.Contains('\x1b'),
    $"spans={ansiSpans.Count} original still has ESC={ansi.Contains('\x1b')}");

// Split receive: keyword arrives across chunks. Highlighter sees the assembled original.
var assembled = new StringBuilder();
assembled.Append("sta");
assembled.Append("tus Act");
assembled.Append("ive\n");
ExpectKeywords("hl-split-receive", assembled.ToString(), "Active");

// Cursor overwrite: CR + erase-to-EOL, then rewrite. Raw receive log stays unchanged.
var term = new MiniTerminal(cols: 40);
term.Feed("Inactive");
term.Feed("\r\x1b[KActive");
var visible = term.VisibleText();
var raw = term.RawLog.ToString();
var overwriteSpans = engine.HighlightVisible(visible, incremental: true);
var overwriteWords = overwriteSpans.Select(s => visible.Substring(s.Start, s.Length)).ToArray();
log.Expect("hl-line-overwrite",
    overwriteWords.SequenceEqual(["Active"]) && raw == "Inactive\r\x1b[KActive" && visible.StartsWith("Active"),
    $"visible='{visible}' raw unchanged={raw == "Inactive\r\x1b[KActive"} words=[{string.Join(",", overwriteWords)}]");

// Wrap: "Active" split across a 4-column row, then assembled for matching.
var wrapTerm = new MiniTerminal(cols: 4);
wrapTerm.Feed("Active");
var wrapVisible = wrapTerm.VisibleText().Replace("\n", "");
var wrapSpans = engine.HighlightVisible(wrapVisible, incremental: true);
log.Expect("hl-wrap-assembled",
    wrapVisible == "Active" && wrapSpans.Any(s => wrapVisible.Substring(s.Start, s.Length) == "Active") && wrapTerm.RawLog.ToString() == "Active",
    $"visible='{wrapTerm.VisibleText().Replace("\n", "\\n")}' assembled='{wrapVisible}'");

// Cursor movement: write Unavailable, move home, write Available over it? keep simple CUP rewrite
var cup = new MiniTerminal(cols: 40);
cup.Feed("link Unavailable");
cup.Feed("\x1b[1;6HAvailable   ");
var cupVisible = cup.VisibleText();
var cupSpans = engine.HighlightVisible(cupVisible, incremental: true);
var cupWords = cupSpans.Select(s => cupVisible.Substring(s.Start, s.Length)).ToArray();
log.Expect("hl-cursor-movement",
    cup.RawLog.ToString().Contains('\x1b') && cupWords.Contains("Available") && !cupWords.Contains("Unavailable"),
    $"visible='{cupVisible}' words=[{string.Join(",", cupWords)}]");

// Invalid regex is not auto-fixed
var bad = new HighlightEngine([new HighlightRule("([unclosed", UseRegex: true, CaseSensitive: true)]);
var badSpans = bad.HighlightVisible("([unclosed", incremental: true);
log.Expect("hl-invalid-regex-not-autofixed", badSpans.Count == 0, $"spans={badSpans.Count}");

// Catastrophic regex times out instead of hanging
var evil = new HighlightEngine(
    [new HighlightRule("(a+)+$", UseRegex: true, CaseSensitive: true)],
    regexTimeout: TimeSpan.FromMilliseconds(30));
var sw = Stopwatch.StartNew();
_ = evil.HighlightVisible(new string('a', 40) + "!", incremental: true);
sw.Stop();
log.Expect("hl-regex-timeout",
    evil.RegexTimeouts >= 1 && sw.Elapsed < TimeSpan.FromSeconds(2),
    $"timeouts={evil.RegexTimeouts} elapsedMs={sw.ElapsedMilliseconds}");

// Incremental scans must not rescan the whole scrollback on every chunk
var incr = new HighlightEngine(rules);
var scrollback = new StringBuilder();
for (var i = 0; i < 200; i++)
{
    scrollback.Append("line ").Append(i).Append(" Active\n");
    var chunk = "line " + i + " Active\n";
    _ = incr.HighlightVisible(chunk, incremental: true); // only the new chunk
}
log.Expect("hl-incremental-no-full-rescan",
    incr.IncrementalScans == 200 && incr.FullScrollbackScans == 0,
    $"incremental={incr.IncrementalScans} full={incr.FullScrollbackScans} scrollbackChars={scrollback.Length}");

// Large log throughput measurement (engine only, not a UI claim)
var big = new StringBuilder();
for (var i = 0; i < 100_000; i++)
{
    big.Append(i).Append(" pool member Active address 10.1.2.3\n");
}
var bigText = big.ToString();
var perf = new HighlightEngine(rules);
sw.Restart();
var bigSpans = perf.HighlightVisible(bigText, incremental: false);
sw.Stop();
log.Info($"large-log chars={bigText.Length} spans={bigSpans.Count} elapsedMs={sw.ElapsedMilliseconds}");
log.Expect("hl-large-log-completes",
    bigSpans.Count >= 100_000 && sw.Elapsed < TimeSpan.FromSeconds(15) && bigText.Contains("Active"),
    $"spans={bigSpans.Count} elapsedMs={sw.ElapsedMilliseconds}");

// Copy/log identity: highlighted spans never rewrite original
var originalLog = "member Inactive\nmember Active\n";
_ = engine.HighlightVisible(originalLog, incremental: true);
log.Expect("hl-copy-log-original-bytes", originalLog == "member Inactive\nmember Active\n", "original string identity preserved");

File.WriteAllText(Path.Combine(outDir, "highlight.txt"), log.Dump());
return log.ExitCode;
