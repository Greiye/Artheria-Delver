using System.Collections.Generic;
using System.Linq;

namespace ParkourClasses;

// What there is to get better at in each class's skill: s its stamina, q its speed (blow or wait), d its damage, f its force. Only what its button was seen
// to do in play, so nobody buys what changes nothing. A new skill needs its letters here, and has nothing to improve until then
public static class SkillGains
{
    private static readonly Dictionary<string, string> Seen = new()
    {
        ["Bard"] = "LTdf RTdf Xsqdf",
        ["Boxer"] = "Bsqdf LBq LTs RBsq Xsqdf Ysqdf",
        ["Brawler"] = "Bsqdf LBqd LTsdf RBs RTsdf Xsqdf Ysqdf",
        ["Capoeirista"] = "Asqdf Bsqdf LBs RTsdf Xsqdf Ysqdf",
        ["Cartomancer"] = "LTqdf RTdf Xsqdf",
        ["Duelist"] = "LBs LTs RBsq RTsdf Xsqdf Ysqdf",
        ["Fighter"] = "Bqdf LBq RBsq Xsqdf Ysqdf",
        ["Generalist"] = "Bqf LBsqdf RTsdf Xsqdf Ysqdf",
        ["Grappler"] = "Bsqd LBsq LTs RBsq RTsqd Xsqdf Ysqdf",
        ["Gunslinger"] = "Bsq Xqdf",
        ["Gymnast"] = "Bsqdf LTs RBsq RTqdf Xsdf Ysdf",
        ["Jiu-Jitsu Fighter"] = "Bqd LBsqdf RBs RTsqd Xsqdf Ysqd",
        ["Karate"] = "Bsqdf LTs Xsqdf Ysqdf",
        ["Luchador"] = "Bsqdf LBsq LTsqdf RTsqdf Xsqdf Ysq",
        ["Monk"] = "Bsqdf LTs RBsq RTsqdf Xsqdf Ysqdf",
        ["Ranger"] = "RTdf Xqf Yqdf",
        ["Rogue"] = "Bqdf RBsq Xqdf Yqdf",
        ["Shieldbearer"] = "Bsq LBsqdf Xqdf Ysqdf",
        ["Sorcerer"] = "Bqdf LTq RTdf Xdf Ydf",
        ["Staff Fighter"] = "Asqdf Bsqdf LBsqdf RTsq Xsqdf Ysqdf",
        ["Stick Fighter"] = "Bsqdf LBsqdf RBsq RTsqdf Xsqdf Ysqdf",
        ["Taekwondo"] = "Bsqdf LTs RTsqdf Xsqdf Ysqdf",
        ["Tinkerer"] = "LTqdf RTdf Xsqdf",
        ["Trapper"] = "LTqdf RBsq RTdf Xsqdf",
        ["Wizard"] = "RBsq RTdf",
    };

    private static readonly Dictionary<string, Gain[]> _of = Seen.SelectMany(c => c.Value.Split(' ').Select(s => (Id: $"{c.Key}.{s.TrimEnd('s', 'q', 'd', 'f')}", Letters: s)))
        .ToDictionary(s => s.Id, s => s.Letters.Where(l => "sqdf".Contains(l)).Select(l => (Gain)"sqdf".IndexOf(l)).ToArray());

    public static Gain[] Of(string skillId) => _of.GetValueOrDefault(skillId, []);
}
