using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;

// What has to be recorded for the lines in our own languages: a line sounds different for every set of word groups the player may know. Written to the file
// given, for tools/record_voices.py, which runs this: godot --headless --path . res://tests/tongue_runs.tscn -- runs.json
public partial class TongueRuns : Node
{
    public override void _Ready()
    {
        System.IO.File.WriteAllText(OS.GetCmdlineUserArgs()[0], JsonSerializer.Serialize(All().Select(r => new[] { r.Tongue.Name.ToLowerInvariant(), r.Name }).DistinctBy(r => (r[0], r[1]))));
        GetTree().Quit();
    }

    public static IEnumerable<(Tongue Tongue, string Name)> All()
    {
        foreach (string file in System.IO.Directory.GetFiles(ProjectSettings.GlobalizePath("res://dialogue"), "*.dialogue", System.IO.SearchOption.AllDirectories).Order())
            foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(file), @"^\s*[a-z_]+: ([^\r\n\[]+)[^\r\n]*#tongue=(\w+)", RegexOptions.Multiline))
            {
                var tongue = Tongues.Of(m.Groups[2].Value);
                if (!tongue.Recorded) continue;
                for (int known = 0; known < 1 << Elven.Groups.Length; known++)
                    foreach (var run in tongue.Hear(m.Groups[1].Value.Trim(), g => (known >> System.Array.IndexOf(Elven.Groups, g) & 1) == 1).Runs)
                        yield return (tongue, SpokenLines.NameOf(run));
            }
    }
}
