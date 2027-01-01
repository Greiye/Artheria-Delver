using System;
using System.Collections.Generic;
using System.Linq;

// The parts of a language that are learned one after another, for every level of it. Words: subtitles are in English. Reading: so is what is written. Listening: so is what is heard
public enum Section { Words, Reading, Listening }

// A language of the real world that can take the place of one of ours (Tongues.RealWorld). Word for word it would be bad grammar, so every line said in it
// is translated as a whole, in pieces that go with the English: "Do not go below=No bajes| in the dark.=en la oscuridad."
public sealed class WorldTongue(string name, Dictionary<string, string> words, params string[] lines)
{
    public string Name { get; } = name;
    public Dictionary<string, string> Words { get; } = words;
    private readonly Dictionary<string, (string English, string Own)[]> _lines = lines
        .Select(line => line.Split('|').Select(p => p.Trim().Split('=')).Select(p => (p[0], p[1])).ToArray())
        .ToDictionary(line => string.Join(' ', line.Select(p => p.Item1)));

    // Null for a line that nobody has translated
    public (string English, string Own)[] Of(string english) => _lines.GetValueOrDefault(english);
}

public static class WorldTongues
{
    public static readonly WorldTongue Spanish = new("Spanish", new()
    {
        ["hello"] = "hola", ["farewell"] = "adiós", ["thanks"] = "gracias", ["please"] = "por favor", ["yes"] = "sí", ["friend"] = "amigo", ["peace"] = "paz", ["welcome"] = "bienvenido",
        ["me"] = "yo", ["you"] = "tú", ["we"] = "nosotros", ["elf"] = "elfo", ["stranger"] = "forastero", ["child"] = "niño", ["queen"] = "reina", ["who"] = "quién",
        ["go"] = "ir", ["see"] = "ver", ["seek"] = "buscar", ["help"] = "ayudar", ["talk"] = "hablar", ["give"] = "dar", ["open"] = "abrir", ["remember"] = "recordar",
        ["gold"] = "oro", ["water"] = "agua", ["stone"] = "piedra", ["light"] = "luz", ["door"] = "puerta", ["star"] = "estrella", ["tree"] = "árbol", ["temple"] = "templo",
        ["danger"] = "peligro", ["not"] = "no", ["free"] = "libre", ["dark"] = "oscuridad", ["death"] = "muerte", ["below"] = "abajo", ["guard"] = "guardia", ["sleep"] = "dormir",
    },
        "Welcome,=Bienvenido,|stranger.=forastero.|I=Yo|guard=guardo|this door.=esta puerta.|Give me=Dame|gold,=oro,|and I open it.=y la abro.",
        "Speak,=Habla,|friend.=amigo.|Who are you?=¿Quién eres?",
        "The temple=El templo|is below.=está abajo.|Our=Nuestra|queen=reina|sleeps there,=duerme allí,|so please,=así que, por favor,|not a=ninguna|light.=luz.",
        "Do not go below=No bajes|in the dark.=en la oscuridad.|There is danger,=Hay peligro,|and death.=y muerte.",
        "Farewell,=Adiós,|friend.=amigo.|Go=Ve|in peace.=en paz.|Remember=Recuerda|the stars.=las estrellas.");
}
