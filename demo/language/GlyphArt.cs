using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// One elven word on the page
public partial class GlyphArt : Control
{
    public GlyphWord Word;
    public Color Ink = new("2b2118");

    public GlyphArt() { MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Draw()
    {
        float side = Mathf.Min(Size.X, Size.Y) * 0.86f;
        if (Word != null) ElvenScript.Draw(this, new Rect2((Size - new Vector2(side, side)) / 2f, new(side, side)), Word, Ink, Mathf.Max(2f, side * 0.032f));
    }
}

// Her voice. Elven is sung out syllable by syllable: five vowels made of a voice's overtones and a breath or a knock before them. Japanese goes through
// the real pronunciation path: the OS text-to-speech voice for Japanese when the machine has one; otherwise a soft tone and the panel says so, rather
// than pretending. The five kana that are only a vowel are made here in that case.
public partial class LanguageVoice : Node
{
    private const int Rate = 22050;
    private const float Syllable = 0.17f, Pause = 0.07f;
    private AudioStreamPlayer _player;
    public bool JapaneseVoiceFound { get; private set; }
    public float LastSeconds { get; private set; }          // how long the last thing said takes

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_player = new AudioStreamPlayer { VolumeDb = -8f });
    }

    public void Say(IEnumerable<GlyphWord> words, bool question = false) => Play(words.Select(w => w.Syllables).ToArray(), question);
    public void Say(GlyphWord word) => Say([word]);
    public void Vowel(char v) => Play([[("", v), ("", v)]], false);

    // Where a mouth lets a voice through, for each vowel
    private static (float, float) Mouth(char v) => v switch { 'a' => (800f, 1250f), 'e' => (480f, 1950f), 'i' => (300f, 2350f), 'o' => (480f, 850f), _ => (330f, 1000f) };

    private void Play((string Consonant, char Vowel)[][] words, bool question)
    {
        int total = words.Sum(w => w.Length), at = 0, each = (int)(Syllable * Rate), said = 0;
        var data = new byte[(total * each + (words.Length - 1) * (int)(Pause * Rate)) * 2];
        var noise = new Random(7);
        double turn = 0;
        foreach (var word in words)
        {
            for (int s = 0; s < word.Length; s++, said++)
            {
                var (low, high) = Mouth(word[s].Vowel);
                bool breath = word[s].Consonant is "s" or "sh" or "h", knock = word[s].Consonant is "t" or "k" or "d", joined = s + 1 < word.Length;
                float pitch = 235f * (s == 0 ? 1.12f : 1f) * (question && said == total - 1 ? 1.35f : 1f - 0.12f * said / total);
                for (int i = 0; i < each; i++, at++)
                {
                    float t = (float)i / each, voice = 0f, open = Mathf.SmoothStep(0f, breath || knock ? 0.4f : 0.16f, t) * (1f - Mathf.SmoothStep(joined ? 0.88f : 0.55f, 1f, t) * (joined ? 0.6f : 1f));
                    turn += Mathf.Tau * pitch * (1f + 0.012f * Mathf.Sin(t * 12f)) / Rate;
                    for (int h = 1; h <= 11; h++)
                    {
                        float f = h * pitch, a = Mathf.Exp(-Mathf.Pow((f - low) / 170f, 2f)) + 0.45f * Mathf.Exp(-Mathf.Pow((f - high) / 260f, 2f)) + 0.12f / h;
                        voice += a * (float)Math.Sin(turn * h);
                    }
                    float hiss = (float)(noise.NextDouble() * 2 - 1) * (breath && t < 0.4f ? 0.22f * Mathf.Sin(t / 0.4f * Mathf.Pi) : knock && t < 0.08f ? 0.4f : 0f);
                    short value = (short)(Mathf.Clamp(voice * open * 0.42f + hiss, -1f, 1f) * 15000f);
                    (data[at * 2], data[at * 2 + 1]) = ((byte)(value & 0xff), (byte)(value >> 8));
                }
            }
            if (said < total) at += (int)(Pause * Rate);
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
