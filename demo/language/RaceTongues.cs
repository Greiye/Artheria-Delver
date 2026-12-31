// The languages of the peoples of Artheria, after what the lore says of them (Peoples and Races in the lore repo). Made for this game: no word is taken
// from Tolkien's languages (checked against their dictionaries on 2026-12-31), so keep it that way when adding one.
// A word is written and said from its sounds: a new one needs no drawing and no recording. A word is up to three syllables, each a vowel (a e i o u)
// with one of the language's sounds before it or none, and may end in one more sound. A new sound goes at the end of the list, so that the others keep their shapes.
public static class RaceTongues
{
    public static readonly Tongue[] All =
    [
        new("Orcish", "g k d r gr kr dr zh th b m t kt sh v", new(105f, 0.88f, 0.15f, Rough: 0.5f, Roll: 1f), "f0a05a", "Deep cuts under a heavy bar", RaceScripts.Orcish,
        [
            .. Elven.Group(Elven.Greetings, ("hello", "grakt"), ("farewell", "vorug"), ("thanks", "dagat"), ("please", "dramu"), ("yes", "kag"), ("friend", "dagrem"), ("peace", "thumak"), ("welcome", "rogrut")),
            .. Elven.Group(Elven.People, ("me", "mokt"), ("you", "vukt"), ("we", "movukt"), ("elf", "vithi"), ("stranger", "krodash"), ("child", "bimuk"), ("queen", "gruzha"), ("who", "kuth")),
            .. Elven.Group(Elven.Actions, ("go", "drevag"), ("see", "mizh"), ("seek", "kragu"), ("help", "thorak"), ("talk", "gabat"), ("give", "druk"), ("open", "kradu"), ("remember", "mogreth")),
            .. Elven.Group(Elven.Things, ("gold", "zhorim"), ("water", "vush"), ("stone", "gokt"), ("light", "zhavu"), ("door", "gromat"), ("star", "kezhi"), ("tree", "drovak"), ("temple", "thograd")),
            .. Elven.Group(Elven.Warnings, ("danger", "rugath"), ("not", "zhakt"), ("free", "razhu"), ("dark", "dumoth"), ("death", "druth"), ("below", "budug"), ("guard", "grubok"), ("sleep", "zhumu")),
        ]),
        new("Infernling", "v s sh z zh kh k x r th l n m h t", new(118f, 0.95f, 0.2f, Rough: 0.3f, Breath: 1.8f), "ff7f6e", "Angular letters round a circle", RaceScripts.Infernling,
        [
            .. Elven.Group(Elven.Greetings, ("hello", "vashen"), ("farewell", "xalith"), ("thanks", "sheviko"), ("please", "nazhi"), ("yes", "ixa"), ("friend", "vesiko"), ("peace", "sulani"), ("welcome", "vashora")),
            .. Elven.Group(Elven.People, ("me", "ekhi"), ("you", "ozhe"), ("we", "ekhiro"), ("elf", "lithun"), ("stranger", "khenoz"), ("child", "nishu"), ("queen", "vezhara"), ("who", "khume")),
            .. Elven.Group(Elven.Actions, ("go", "zorath"), ("see", "ikesh"), ("seek", "xirika"), ("help", "sovaz"), ("talk", "themu"), ("give", "lazhe"), ("open", "uxar"), ("remember", "mezhoril")),
            .. Elven.Group(Elven.Things, ("gold", "azhumi"), ("water", "shulo"), ("stone", "azhul"), ("light", "ikhara"), ("door", "uthezi"), ("star", "xivan"), ("tree", "reshoth"), ("temple", "hazhuran")),
            .. Elven.Group(Elven.Warnings, ("danger", "xoruni"), ("not", "neza"), ("free", "vilakhe"), ("dark", "murokh"), ("death", "thazhon"), ("below", "zukhel"), ("guard", "korashi"), ("sleep", "silumo")),
        ]),
        new("Halfling", "p b t d l n w m r k f pl bl tw y", new(300f, 1.18f, 0.125f, Swing: 0.22f), "ffd86b", "One line of loops, going up and down like a tune", RaceScripts.Halfling,
        [
            .. Elven.Group(Elven.Greetings, ("hello", "piloli"), ("farewell", "tadeli"), ("thanks", "fubelo"), ("please", "pitiwi"), ("yes", "yubo"), ("friend", "pimolo"), ("peace", "lumabi"), ("welcome", "welibu")),
            .. Elven.Group(Elven.People, ("me", "mimo"), ("you", "nuyo"), ("we", "mimonu"), ("elf", "talili"), ("stranger", "wodofu"), ("child", "bidipi"), ("queen", "ronela"), ("who", "wapu")),
            .. Elven.Group(Elven.Actions, ("go", "twipo"), ("see", "pikelo"), ("seek", "fidodi"), ("help", "kebo"), ("talk", "blawilo"), ("give", "dolepi"), ("open", "plopa"), ("remember", "memowi")),
            .. Elven.Group(Elven.Things, ("gold", "budila"), ("water", "plipu"), ("stone", "dobu"), ("light", "winili"), ("door", "lopalo"), ("star", "twilika"), ("tree", "rabolo"), ("temple", "bomodu")),
            .. Elven.Group(Elven.Warnings, ("danger", "rukaru"), ("not", "nopi"), ("free", "yalipo"), ("dark", "mukubu"), ("death", "doluma"), ("below", "dunobo"), ("guard", "kadaku"), ("sleep", "nunimo")),
        ]),
        new("Beastmen", "r rr k kk kr t tk w h hr g y gr ch", new(150f, 0.92f, 0.16f, Rough: 0.85f, Roll: 1f, Breath: 1.5f, Swing: 0.12f), "d9b48a", "Claw marks and paw prints, side by side", RaceScripts.Beastmen,
        [
            .. Elven.Group(Elven.Greetings, ("hello", "hrawu"), ("farewell", "owuwa"), ("thanks", "rruhu"), ("please", "yiri"), ("yes", "hrak"), ("friend", "rrawu"), ("peace", "wurru"), ("welcome", "hawaru")),
            .. Elven.Group(Elven.People, ("me", "gra"), ("you", "kika"), ("we", "gragra"), ("elf", "chiriki"), ("stranger", "kkoru"), ("child", "yiyi"), ("queen", "rragowa"), ("who", "huka")),
            .. Elven.Group(Elven.Actions, ("go", "takka"), ("see", "kkihe"), ("seek", "horroka"), ("help", "garru"), ("talk", "yowaki"), ("give", "tkura"), ("open", "krakka"), ("remember", "rowoha")),
            .. Elven.Group(Elven.Things, ("gold", "chikka"), ("water", "wirruwi"), ("stone", "tokka"), ("light", "hraya"), ("door", "owukka"), ("star", "yichi"), ("tree", "krutuwa"), ("temple", "gowurra")),
            .. Elven.Group(Elven.Warnings, ("danger", "kkiyikki"), ("not", "akki"), ("free", "wowaha"), ("dark", "grohu"), ("death", "grakko"), ("below", "tugowu"), ("guard", "gorraka"), ("sleep", "hurruhu")),
        ]),
        new("Giant", "m dh g b l r th h v n d gh mb w", new(68f, 0.74f, 0.27f, Rough: 0.12f), "9fc4ff", "Great knots, every one with six ends", RaceScripts.Giant,
        [
            .. Elven.Group(Elven.Greetings, ("hello", "hoomu"), ("farewell", "vaaloon"), ("thanks", "dhoolu"), ("please", "aloomi"), ("yes", "vuum"), ("friend", "oomaru"), ("peace", "looruum"), ("welcome", "haamboo")),
            .. Elven.Group(Elven.People, ("me", "uum"), ("you", "oodh"), ("we", "uumoo"), ("elf", "liith"), ("stranger", "ghaavo"), ("child", "mimbuu"), ("queen", "raghoona"), ("who", "huuvo")),
            .. Elven.Group(Elven.Actions, ("go", "duumba"), ("see", "oovaa"), ("seek", "ghuuro"), ("help", "bahoom"), ("talk", "lamuu"), ("give", "dhaavu"), ("open", "moowan"), ("remember", "oonimuu")),
            .. Elven.Group(Elven.Things, ("gold", "guulona"), ("water", "wuulo"), ("stone", "dhoomba"), ("light", "aaluum"), ("door", "moohuth"), ("star", "iivaa"), ("tree", "buuroo"), ("temple", "dhaaroom")),
            .. Elven.Group(Elven.Warnings, ("danger", "guuroth"), ("not", "noogh"), ("free", "viirahu"), ("dark", "muughoo"), ("death", "thuumo"), ("below", "dhuuvum"), ("guard", "baarugh"), ("sleep", "hoonuu")),
        ]),
        // Felidae's towers by the toll roads are theirs
        new("Catfolk", "m p r rr n ny s sh f y l t k g", new(205f, 1.05f, 0.16f, Rough: 0.35f, Roll: 1f, Breath: 1.3f, Swing: 0.18f), "f2c078", "Eyes with whiskers, wide open or half shut", RaceScripts.Catfolk,
        [
            .. Elven.Group(Elven.Greetings, ("hello", "murrau"), ("farewell", "fashio"), ("thanks", "purrua"), ("please", "miyu"), ("yes", "nyau"), ("friend", "mirrao"), ("peace", "purrasha"), ("welcome", "nyaumi")),
            .. Elven.Group(Elven.People, ("me", "mirru"), ("you", "tirru"), ("we", "mirrunya"), ("elf", "lishai"), ("stranger", "yorrai"), ("child", "kituni"), ("queen", "marrasha"), ("who", "kiyao")),
            .. Elven.Group(Elven.Actions, ("go", "pashu"), ("see", "yairu"), ("seek", "sunyaf"), ("help", "nyapa"), ("talk", "maoli"), ("give", "payu"), ("open", "purrik"), ("remember", "rimiya")),
            .. Elven.Group(Elven.Things, ("gold", "shirrai"), ("water", "fishua"), ("stone", "tarrok"), ("light", "sholiu"), ("door", "parresh"), ("star", "tishai"), ("tree", "karrash"), ("temple", "felishar")),
            .. Elven.Group(Elven.Warnings, ("danger", "shurrak"), ("not", "nyek"), ("free", "faorri"), ("dark", "nyoku"), ("death", "kirrash"), ("below", "tunyo"), ("guard", "gurrat"), ("sleep", "purrum")),
        ]) { Levels = true, Recorded = false, World = WorldTongues.Spanish },
    ];
}
