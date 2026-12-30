using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

// The merged pull requests in this build, newest first. The project file asks git for them with every build, so nobody types them in.
public static partial class BuildHistory
{
    private static readonly (int Pr, string Line)[] All = Read(Embedded());

    public static int LatestPr => All.Length > 0 ? All[0].Pr : 0;       // 0 without git history
    public static string Changes => All.Length > 0 ? string.Join("\n", All.Select(a => a.Line)) : "This build was made without the project's history.";

    // Lines like "ab364a7 (Sword model (#79), 2026-12-29)" or "2220cbb (Merge pull request #78 from Greiye/some-branch, 2026-12-29)"
    public static (int Pr, string Line)[] Read(string log) => log.Split('\n').Select(l => Entry().Match(l.Trim())).Where(m => m.Success).Select(m =>
    {
        string title = m.Groups["title"].Value;
        var squashed = Squashed().Match(title);
        var merged = Merged().Match(title);
        if (!squashed.Success && !merged.Success) return default;
        int pr = int.Parse((squashed.Success ? squashed : merged).Groups["pr"].Value);
        string what = squashed.Success ? squashed.Groups["what"].Value : merged.Groups["branch"].Value.Replace('-', ' ');
        return (pr, $"PR #{pr} ({m.Groups["date"].Value}) — {what}");
    }).Where(e => e.Item1 > 0).DistinctBy(e => e.Item1).ToArray();

    private static string Embedded()
    {
        using var stream = typeof(BuildHistory).Assembly.GetManifestResourceStream("build_history.txt");
        if (stream == null) return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"^\w+ \((?<title>.*), (?<date>\d{4}-\d\d-\d\d)\)$")] private static partial Regex Entry();
    [GeneratedRegex(@"^(?<what>.*\S)\s*\(#(?<pr>\d+)\)$")] private static partial Regex Squashed();
    [GeneratedRegex(@"^Merge pull request #(?<pr>\d+) from [^/]+/(?<branch>.*)$")] private static partial Regex Merged();
}
