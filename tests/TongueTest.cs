using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using SkillTree;

// Every people's language: words, writing and voice, what is heard of a line with some of the words, and a whole talk in the Speakers' ring.
// Run: godot --headless --fixed-fps 60 --path . res://tests/tongue_test.tscn
public partial class TongueTest : Node
{
    private int _failures, _checks;

    private void Check(string what, bool ok, string saw = "")
    {
        _checks++;
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : $"  ({saw})")}");
    }

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        try { Words(); Hearing(); Tree(); Voices(); Lines(); Recorded(); Levels(); World(); await Hands(); await Ring(); await Swapped(); }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? $"ALL PASSED ({_checks} checks)" : $"{_failures} of {_checks} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Everything said in English, and the Japanese phrases, have a clip. Whoever writes a line runs tools/record_voices.py
    private void Recorded()
    {
        var silent = new List<string>();
        int lines = 0;
        void Said(string who, string text)
        {
            if (!text.Any(char.IsLetter)) return;
            lines++;
            if (!(SpokenLines.Of(who, text)?.GetLength() > 0.4)) silent.Add($"{who}: {text}");
        }
        foreach (string file in System.IO.Directory.GetFiles(ProjectSettings.GlobalizePath("res://dialogue"), "*.dialogue", System.IO.SearchOption.AllDirectories))
            foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(file), @"^\s*([a-z_]+): ([^\r\n]+)", RegexOptions.Multiline))
                if (!m.Value.Contains("#tongue=")) Said(m.Groups[1].Value, Regex.Replace(m.Groups[2].Value, @"\s*\[#.*?\]", "").Trim());
        foreach (string file in System.IO.Directory.GetFiles(ProjectSettings.GlobalizePath("res://demo/chapter1"), "*.cs"))
            foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(file), @"ompany\??\.(?:Say|Shout)\(""[^""]*"", ""([^""]+)""\)")) Said("companion", m.Groups[1].Value);
        foreach (var phrase in LanguageCornerData.Phrases) Said("japanese", phrase.Japanese);
        Check("Every line has a voice: run tools/record_voices.py", lines > 70 && silent.Count == 0, $"{lines} lines. Silent: {string.Join(" / ", silent)}");
        var runs = TongueRuns.All().DistinctBy(r => (r.Tongue.Name, r.Name)).ToArray();
        var unsaid = runs.Where(r => !(SpokenLines.Of(r.Tongue.Name, r.Name)?.GetLength() > 0.15)).ToArray();
        Check("So has every mix of known and unknown words, in our languages", runs.Length > 300 && unsaid.Length == 0, $"{runs.Length} pieces. Silent: {string.Join(" / ", unsaid.Take(8).Select(r => $"{r.Tongue.Name}: {r.Name}"))}");
        var half = Tongues.Of("Orcish").Hear("Hello, stranger. I guard this door. Who are you?", g => g is Elven.People or Elven.Actions);
        var whole = SpokenLines.Of(Tongues.Of("Orcish"), half);
        Check("A line is one sound, as long as its pieces", whole != null && Mathf.Abs(whole.GetLength() - half.Runs.Sum(r => SpokenLines.Of("Orcish", SpokenLines.NameOf(r)).GetLength())) < 0.05, $"{whole?.GetLength():0.00} s");
        Check("A sum of money in a line doesn't matter to its clip", SpokenLines.Of("dealmaker", "585 gold, and you knew it was a battery. So. What does a rich delver do with it?") != null);
    }

    private void Words()
    {
        var spoken = new HashSet<string>();
        foreach (var t in Tongues.All)
        {
            Check($"{t.Name}: the same forty, in the same groups", t.Words.Select(w => (w.Id, w.Group)).SequenceEqual(Elven.Words.Select(w => (w.Id, w.Group))));
            Check($"{t.Name}: only its own sounds", t.Words.All(w => w.Syllables.All(s => s.Consonant == "" || t.Sound(s.Consonant) >= 0)));
            var twice = t.Words.Where(w => !spoken.Add(w.Spoken)).ToArray();
            Check($"{t.Name}: no word is in there twice, or in another", twice.Length == 0, string.Join(", ", twice.Select(w => w.Spoken)));
            var outside = t.Words.Where(w => t.Draw(w).Any(s => s.Points.Any(p => p.X is < -0.03f or > 1.03f || p.Y is < -0.03f or > 1.03f))).ToArray();
            Check($"{t.Name}: writing stays in its box", outside.Length == 0, string.Join(", ", outside.Select(w => w.Spoken)));
            var alike = t.Words.GroupBy(w => string.Join("|", t.Draw(w).Select(s => s.Filled + string.Join(",", s.Points.Select(p => $"{p.X:0.00} {p.Y:0.00}"))))).Where(g => g.Count() > 1).ToArray();
            Check($"{t.Name}: no two words are written the same", alike.Length == 0, string.Join("; ", alike.Select(g => string.Join("=", g.Select(w => w.Spoken)))));
            var solid = t.Words.SelectMany(w => t.Draw(w).Where(s => s.Filled).Select(s => (w, s.Points[0].IsEqualApprox(s.Points[^1]) ? s.Points[..^1] : s.Points))).Where(s => Geometry2D.TriangulatePolygon(s.Item2).Length == 0).ToArray();
            Check($"{t.Name}: every filled shape can be drawn", solid.Length == 0, string.Join(", ", solid.Select(s => s.w.Spoken).Distinct()));
        }
    }

    private void Hearing()
    {
        var orc = Tongues.Of("orcish");
        const string line = "Stranger, do not seek the gold. The guard sleeps.";
        string With(params string[] groups) => orc.Hear(line, groups.Contains).Plain;
        string S(string id) => orc.Word(id).Spoken;
        string Up(string s) => char.ToUpper(s[0]) + s[1..];
        Check("All known: plain English", With(Elven.Groups) == line, With(Elven.Groups));
        Check("Nothing known: all of it Orcish", With() == $"{Up(S("stranger"))}, {S("not")} {S("seek")} {S("gold")}. {Up(S("guard"))} {S("sleep")}.", With());
        string some = With(Elven.People, Elven.Things);
        Check("Some known: those in English, the others as they are said", some == $"Stranger, {S("not")} {S("seek")} the gold. {Up(S("guard"))} {S("sleep")}.", some);
        var heard = orc.Hear(line, g => g == Elven.People);
        Check("What isn't understood is marked", heard.Pieces.Where(p => p.Foreign).Count() == 5 && heard.Known == 1 && heard.Count == 6, $"{heard.Known} of {heard.Count}");
        Check("The voice says every word, known or not", orc.Hear(line, _ => true).Words.SequenceEqual(orc.Hear(line, _ => false).Words));
        string Runs(params string[] known) => string.Join(" | ", orc.Hear(line, known.Contains).Runs.Select(SpokenLines.NameOf));
        Check("What is known is said in English, the rest in the language", Runs(Elven.People, Elven.Things) == "Stranger, | ~not seek | the gold. | ~guard sleep." && Runs(Elven.Groups) == line.Replace(". ", ". | ") && Runs() == "~stranger, not seek gold. | ~guard sleep.", Runs(Elven.People, Elven.Things) + " / " + Runs());
        Check("A question is one", orc.Hear("Who are you?", _ => true).Question && !heard.Question);
    }

    private void Tree()
    {
        var c = new CampaignSkills();
        c.State.Points = 9;
        foreach (var t in Tongues.All)
        {
            var d = SkillTreeData.Discipline(t.Name);
            Check($"{t.Name} is in the skill tree", d?.Type == SkillTreeData.Languages && d.Nodes.Length == (t.Levels ? 16 : 6));
        }
        Check("Not before somebody has spoken it", !SkillTreeData.Buy(c.State, "Orcish.Script") && c.State.LastMessage.Contains("speaks Orcish"), c.State.LastMessage);
        Check("Meeting a speaker shows it, once, and only that one", c.Meet("Orcish") && !c.Meet("Orcish") && !c.State.Taught.Contains("Giant"));
        var words = SkillTreeData.Beside(SkillTreeData.Node("Orcish.Script")).First(n => n.Discipline == "Orcish");
        Check("Then its words can be learned", SkillTreeData.Buy(c.State, words.Id) && c.KnowsWords(words.Name, "Orcish") && !c.KnowsWords(words.Name) && !c.KnowsWords(words.Name, "Giant"), words.Id);
    }

    private void Voices()
    {
        var voice = new LanguageVoice();
        AddChild(voice);
        var player = voice.GetChildren().OfType<AudioStreamPlayer>().Single();
        var sounds = new HashSet<string>();
        foreach (var t in Tongues.All)
        {
            voice.Say(t.Hear("Hello, friend. Danger!", _ => false).Words, false, t.Voice);
            byte[] data = ((AudioStreamWav)player.Stream).Data;
            double sum = 0; int most = 0;
            for (int i = 0; i + 1 < data.Length; i += 2) { int v = (short)(data[i] | data[i + 1] << 8); sum += (double)v * v; most = Mathf.Max(most, Mathf.Abs(v)); }
            double level = System.Math.Sqrt(sum / (data.Length / 2));
            Check($"{t.Name} is heard", level > 700 && voice.LastSeconds is > 1f and < 5f && sounds.Add($"{voice.LastSeconds:0.000} {level:0}"), $"{voice.LastSeconds:0.0} s, level {level:0}, most {most}");
        }
        voice.QueueFree();
    }

    private void Lines()
    {
        int said = 0;
        foreach (string file in new[] { SpeakersRing.Talks })
            foreach (string line in FileAccess.GetFileAsString(file).Split('\n').Where(l => l.Contains("#tongue=")))
            {
                said++;
                string text = Regex.Match(line, @"^\s*\w+:\s*(.*?)\s*\[#").Groups[1].Value;
                var not = Vocabulary.Unsayable(text).ToArray();
                if (not.Length > 0 || Tongues.Of(Regex.Match(line, @"#tongue=(\w+)").Groups[1].Value) == null) Check($"Can be said: {text}", false, string.Join(", ", not));
            }
        Check("Every line has words for all of it", said > 12, $"{said} lines");
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    // Five levels, the lowest first, each its words, then reading, then listening
    private void Levels()
    {
        var c = new CampaignSkills();
        c.State.Points = 15;
        c.Meet("Catfolk");
        string Id(string group, Section section) => SkillTreeData.IdOf(group, "Catfolk", section);
        Check("A level can't be skipped", !SkillTreeData.Buy(c.State, Id(Elven.People, Section.Words)) && c.State.LastMessage.Contains("Level 5: Listening"), c.State.LastMessage);
        Check("Nor its words", !SkillTreeData.Buy(c.State, Id(Elven.Greetings, Section.Listening)), c.State.LastMessage);
        SkillTreeData.Buy(c.State, Id(Elven.Greetings, Section.Words));
        Check("Words alone are not read or heard yet", c.Knows(Elven.Greetings, "Catfolk", Section.Words) && !c.Knows(Elven.Greetings, "Catfolk", Section.Reading) && !c.Knows(Elven.Greetings, "Catfolk", Section.Listening));
        var rest = SkillTreeData.Discipline("Catfolk").Nodes[2..];
        Check("All five in turn for 15 points", rest.All(n => SkillTreeData.Buy(c.State, n.Id)) && c.State.Points == 0 && rest[^1].Name.StartsWith("Level 1"), $"{rest[^1].Name}, {c.State.Points} left");
        Check("A language without levels is read and heard with its words", !c.Knows(Elven.People, "Orcish", Section.Listening));
    }

    // The same talk in a language of the real world
    private void World()
    {
        var cat = Tongues.Of("Catfolk");
        string[] lines = [.. Regex.Matches(FileAccess.GetFileAsString(SpeakersRing.Talks), @"^\s*catfolk: ([^\[\r\n]+?) \[", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];
        string Seen(string line, params string[] groups) => cat.Hear(line, groups.Contains).Plain;
        string ours = Seen(lines[0]);
        Tongues.RealWorld = true;
        Check("Swapped for Spanish it is Spanish", cat.Shown == "Spanish" && Seen(lines[0]) == "Bienvenido, forastero. Yo guardo esta puerta. Dame oro, y la abro." && ours.StartsWith("Nyaumi, yorrai."), $"{ours} / {Seen(lines[0])}");
        Check("Known words are English there too", Seen(lines[0], Elven.People, Elven.Things) == "Bienvenido, stranger. I guardo this door. Dame gold, y la abro.", Seen(lines[0], Elven.People, Elven.Things));
        var not = lines.Where(l => cat.Real.Of(l) == null).ToArray();
        Check("Every line has a translation", lines.Length == 5 && not.Length == 0, string.Join(" / ", not));
        Check("Every word too", cat.Words.All(w => cat.Real.Words.ContainsKey(w.Id)) && cat.Real.Words.Count == 40);
        var heard = cat.Hear(lines[3], _ => false);
        Check("The hands still know what is said", heard.Acts.Select(a => a.Text).SequenceEqual(["not go below dark.", "danger, death."]), string.Join(" / ", heard.Acts.Select(a => a.Text)));
        Check("The others stay as they are", Tongues.Of("Orcish").Shown == "Orcish");
        Tongues.RealWorld = false;
        Check("And back again", Seen(lines[0]) == ours);
    }

    private async Task Swapped()
    {
        var ring = SpeakersRing.Now;
        Tongues.RealWorld = true;
        ring.Talk("Catfolk");
        await Frames(5);
        Check("A talk in Spanish is silent until it is recorded, and still typed out", !ring.Talking.Voice.Speaking && ring.Talking.Balloon.BodyText.StartsWith("Bienvenido"), ring.Talking.Balloon.BodyText);
        Tongues.RealWorld = false;
    }

    // The hands go with the words, known or not, and at the time they are heard
    private async Task Hands()
    {
        var none = Elven.Words.Where(w => TalkGestures.Of(w.Id) == null).Select(w => w.Id).ToArray();
        Check("Every word has a gesture", none.Length == 0, string.Join(", ", none));
        var orcish = Tongues.Of("Orcish");
        var half = orcish.Hear("I guard this door. Who are you?", g => g != orcish.Word("door").Group);
        var acts = TalkGestures.Of(half.Runs, [.. half.Runs.Select(r => (float)SpokenLines.Of("Orcish", SpokenLines.NameOf(r)).GetLength())]);
        float door = (float)SpokenLines.Of("Orcish", SpokenLines.NameOf(half.Runs[0])).GetLength();
        var at = acts.FirstOrDefault(a => a.Gesture == TalkGestures.Of("door"));
        Check("A word that isn't known is acted out when it is heard", at.Gesture != null && Mathf.Abs(at.At - door) < 0.01f, $"{at.At:0.00} s, heard at {door:0.00} s");
        Check("In the order of the line", acts.Select(a => a.At).SequenceEqual(acts.Select(a => a.At).Order()) && acts[0].Gesture == TalkGestures.Of("me") && acts[^1].Gesture == TalkGestures.Of("you"));

        var who = new Townsfolk { Name = "Speaker", Called = "" };
        AddChild(who);
        await Frames(5);
        var skeleton = (Skeleton3D)who.FindChildren("*", "Skeleton3D", true, false)[0];
        var motion = TalkMotion.On(who, skeleton);
        Vector3 toward = new(0f, 1.6f, -3f);
        motion.Speak("suspicious", toward, [(0.6f, TalkGestures.Of("star")), (0.7f, TalkGestures.Of("door")), (1.4f, TalkGestures.Of("not"))]);
        await Frames(12);
        bool early = motion.Hands != null;
        await Frames(32);
        Check("The hand comes up with its word, not before", !early && motion.Hands == TalkGestures.Of("star"));
        await Frames(16);
        Check("One gesture isn't cut off by the next word", motion.Hands == TalkGestures.Of("star"));
        await Frames(20);
        Check("No is a shake of the head", motion.HeadSays == TalkGestures.Of("not"));
        motion.Speak("neutral", toward);
        Check("A new line drops what was left", motion.Hands == null && motion.HeadSays == null);
        who.QueueFree();
    }

    private async Task Ring()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(map);
        await Frames(20);
        var ring = SpeakersRing.Open(map.GetNode<DemoPlayer>("Player"));
        await Frames(20);
        Check("One of each people", ring.People.Count == Tongues.All.Length);
        foreach (int level in new[] { 0, 3, 5 })
            foreach (var t in Tongues.All)
            {
                ring.Level = level;
                ring.Talk(t.Name);
                await Frames(5);
                var talk = ring.Talking;
                bool voiced = true, right = true, locked = true;
                int lines = 0;
                for (int i = 0; i < 40 && IsInstanceValid(talk) && talk.IsActive; i++)
                {
                    if (talk.Heard is { } h)
                    {
                        lines++;
                        voiced &= talk.Voice.LastSeconds > 0.2f && talk.Voice.Speaking && SpokenLines.Of(t, h) != null == t.Recorded;
                        right &= h.Plain == talk.Balloon.BodyText && (level == 0 ? h.Known == 0 : level < 5 || h.Known == h.Count);
                    }
                    talk.Balloon.CompleteTyping();
                    if (talk.Balloon.ResponseCount == 0) talk.Balloon.Advance();
                    else
                    {
                        int secret = Enumerable.Range(0, talk.Balloon.ResponseCount).First(n => talk.Balloon.ResponseText(n).Contains("needs the"));
                        locked &= talk.Balloon.ResponseDisabled(secret) == level < 5;
                        talk.Balloon.ChooseResponse(level == 5 && lines < 4 ? secret : talk.Balloon.ResponseCount - 1);
                    }
                    await Frames(3);
                }
                Check($"{t.Name}, {level} groups known: a whole talk", lines >= 2 && voiced && right && locked && !IsInstanceValid(talk), $"{lines} lines, voiced {voiced}, words {right}, secret {locked}");
            }
        ring.Level = 0;
    }
}
