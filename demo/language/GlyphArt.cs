using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// One word on the page, elven unless it says otherwise
public partial class GlyphArt : Control
{
    public GlyphWord Word;
    public Tongue Tongue = Tongues.Elven;
    public Color Ink = new("2b2118");

    public GlyphArt() { MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Draw()
    {
        float side = Mathf.Min(Size.X, Size.Y) * 0.86f;
        if (Word != null) ElvenScript.Draw(this, new Rect2((Size - new Vector2(side, side)) / 2f, new(side, side)), Tongue, Word, Ink, Mathf.Max(2f, side * 0.032f));
    }
}

// A voice. A word is sung out syllable by syllable: five vowels made of a voice's overtones and a breath or a knock before them, high or low, smooth or
// growling as the language has it (Timbre). Japanese goes through
// the real pronunciation path: the OS text-to-speech voice for Japanese when the machine has one; otherwise a soft tone and the panel says so, rather
// than pretending. The five kana that are only a vowel are made here in that case.
public partial class LanguageVoice : Node
{
    private const int Rate = 22050;
    private const float Pause = 0.07f, Stop = 0.32f;
    private AudioStreamPlayer _player;
    public bool JapaneseVoiceFound { get; private set; }
    public float LastSeconds { get; private set; }          // how long the last thing said takes

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_player = new AudioStreamPlayer { VolumeDb = -8f });
    }

    // A null among the words is where a sentence ends
    public void Say(IEnumerable<GlyphWord> words, bool question = false, Timbre voice = null) => Play([.. words.Select(w => w?.Syllables ?? [])], question, voice ?? Tongues.Elven.Voice);
    public void Hush() => _player.Stop();
    public bool Speaking => _player.Playing;
    public void Say(GlyphWord word) => Say([word]);
    public void Vowel(char v) => Play([[("", v), ("", v)]], false, Tongues.Elven.Voice);

    // Where a mouth lets a voice through, for each vowel
    private static (float, float) Mouth(char v) => v switch { 'a' => (800f, 1250f), 'e' => (480f, 1950f), 'i' => (300f, 2350f), 'o' => (480f, 850f), _ => (330f, 1000f) };

    private void Play((string Consonant, char Vowel)[][] words, bool question, Timbre voice)
    {
        int each = (int)(voice.Syllable * Rate), total = words.Sum(w => w.Length), at = 0, said = 0;
        int Long(char vowel) => vowel == ' ' ? each / 2 : each;
        var data = new byte[words.Select((w, i) => w.Sum(s => Long(s.Vowel)) + (w.Length == 0 ? (int)(Stop * Rate) : i + 1 < words.Length ? (int)(Pause * Rate) : 0)).Sum() * 2];
        var noise = new Random(7);
        int overtones = Mathf.CeilToInt(2450f / voice.Pitch);
        var loud = new float[overtones + 1];
        float level = 0.42f * Mathf.Min(1f, Mathf.Sqrt(voice.Pitch / 235f));        // a low voice has more overtones under each vowel
        double turn = 0;
        for (int k = 0; k < words.Length; k++)
        {
            var word = words[k];
            if (word.Length == 0) { at += (int)(Stop * Rate); continue; }
            for (int s = 0; s < word.Length; s++, said++)
            {
                var (consonant, vowel) = word[s];
                bool end = vowel == ' ';
                var (low, high) = Mouth(end ? 'u' : vowel);
                (low, high) = (low * voice.Mouth, high * voice.Mouth);
                bool Any(string sounds) => consonant.IndexOfAny(sounds.ToCharArray()) >= 0;
                bool breath = Any("shzxfc"), knock = Any("tkdpbg"), rolls = voice.Roll > 0f && Any("r"), joined = s + 1 < word.Length;
                float pitch = voice.Pitch * (s == 0 ? 1.12f : 1f) * (1f + voice.Swing * (said % 2 == 0 ? 0.5f : -0.5f)) * (question && said == total - 1 ? 1.35f : 1f - 0.12f * said / total);
                for (int h = 1; h <= overtones; h++)
                {
                    float f = h * pitch;
                    loud[h] = Mathf.Exp(-Mathf.Pow((f - low) / 170f, 2f)) + 0.45f * Mathf.Exp(-Mathf.Pow((f - high) / 260f, 2f)) + 0.12f / h;
                }
                int length = Long(vowel);
                for (int i = 0; i < length; i++, at++)
                {
                    float t = (float)i / length, sound = 0f, open = Mathf.SmoothStep(0f, breath || knock ? 0.4f : 0.16f, t) * (1f - Mathf.SmoothStep(joined ? 0.88f : 0.55f, 1f, t) * (joined ? 0.6f : 1f));
                    turn += Mathf.Tau * pitch * (1f + 0.012f * Mathf.Sin(t * 12f)) / Rate;
                    for (int h = 1; h <= overtones; h++) sound += loud[h] * (float)Math.Sin(turn * h);
                    if (end) open *= 0.35f;
                    if (rolls && t < 0.45f) open *= 1f - voice.Roll * 0.8f * (0.5f + 0.5f * Mathf.Sin(i * Mathf.Tau * 27f / Rate));
                    open *= 1f - voice.Rough * 0.6f * (0.5f + 0.5f * (float)Math.Sin(turn * 0.5)) - voice.Rough * 0.25f * (float)noise.NextDouble();
                    float hiss = (float)(noise.NextDouble() * 2 - 1) * (breath && t < 0.4f ? 0.22f * voice.Breath * Mathf.Sin(t / 0.4f * Mathf.Pi) : knock && t < 0.08f ? 0.4f : 0f);
                    short value = (short)(Mathf.Clamp(sound * open * level + hiss, -1f, 1f) * 15000f);
                    (data[at * 2], data[at * 2 + 1]) = ((byte)(value & 0xff), (byte)(value >> 8));
                }
            }
            if (k + 1 < words.Length) at += (int)(Pause * Rate);
        }
        LastSeconds = data.Length / 2f / Rate;
        _player.Stream = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = data };
        _player.Play();
    }

    // True when a real Japanese voice spoke it.
    public bool SpeakJapanese(string text)
    {
        try
        {
            foreach (var voice in DisplayServer.TtsGetVoicesForLanguage("ja"))
            {
                JapaneseVoiceFound = true;
                DisplayServer.TtsSpeak(text.Replace("___", ""), voice, 50, 1f, 0.9f);
                return true;
            }
        }
        catch (Exception) { /* no TTS on this machine: the tone below */ }
        JapaneseVoiceFound = false;
        var kana = LanguageCornerData.KanaARow.FirstOrDefault(k => k.Kana == text);
        Vowel(kana.Sound?[0] ?? 'u');
        return false;
    }
}
