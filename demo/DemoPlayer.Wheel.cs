using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The next-weapon button: a tap draws the next one, holding it opens a wheel. The right stick picks and letting go draws. Nothing pauses.
public partial class DemoPlayer
{
    private const float HoldForWheel = 0.25f;
    private float _wheelHeld = -1f;
    public WeaponWheel Wheel { get; private set; }

    private bool _orbPage, _wheelByShoulder;
    private WeaponItem _last;       // what a tap of LB brings back
    private bool _lbTapped;

    private WeaponItem[] Page => _orbPage ? _orbItems : [null, .. Weapons.Items.Where(i => i.Slot != Weapon.Knife || i.Count > 0)];
    private WeaponItem InHand => Toys.Kind != ToyKind.None ? HeldToyItem : Orbs.Held != SpellOrbs.OrbKind.None ? HeldOrbItem : Weapons.Current == Weapon.None ? null : Weapons.Item;

    // As in Red Dead Redemption 2: hold LB for the wheel, RB turns the page, the right stick picks, letting go equips. A tap of LB holsters, or draws the last one.
    private void ReadWheel(float dt)
    {
        _lbTapped = false;
        MoveList.Belt = Classes.HasBelt ? (string)ClassController.BeltAction : "";
        Weapons.HostStepsThrough = Classes.Kit == null || Classes.HasBelt;
        if ((Classes.Kit != null && !Classes.HasBelt) || !InputMap.HasAction(Weapons.NextAction)) { if (!_steeredWheel) Wheel.Close(); _wheelHeld = -1f; return; }
        StringName shoulder = ButtonMap.Id("grapple_throw");
        if (_wheelHeld < 0f)
        {
            _wheelByShoulder = !InTown && !Classes.HasBelt && Input.IsActionJustPressed(shoulder);
            if (_wheelByShoulder || Input.IsActionJustPressed(Weapons.NextAction)) _wheelHeld = 0f;
            if (_wheelHeld < 0f) return;
        }
        if (Input.IsActionPressed(_wheelByShoulder ? shoulder : Weapons.NextAction))
        {
            if ((_wheelHeld += dt) < HoldForWheel) return;
            if (!Wheel.IsOpen) { _orbPage = HandHolds; Wheel.Open(Page, InHand); }
            else if (Input.IsActionJustPressed(WheelPageAction)) { _orbPage = !_orbPage; Wheel.Open(Page, InHand); }
            Wheel.Point(Classes.LookStick);
            return;
        }
        _wheelHeld = -1f;
        if (Wheel.IsOpen) { if (InTown) PickInTown(Wheel.Picked); else Choose(Wheel.Picked); Wheel.Close(); }
        else if (InTown) return;
        else if (_wheelByShoulder) _lbTapped = true;
        else { EquipOrb(SpellOrbs.OrbKind.None); Weapons.DrawNext(); }
    }

    // The steered weapons and the spell orbs, for any class: the draw button held opens the same wheel, and letting go takes the pick in hand
    private bool _steeredWheel;
    private System.Collections.Generic.IEnumerable<WeaponItem> OrbsToHand => _orbItems.Where(i => KindOf(i) != SpellOrbs.OrbKind.None || ToyOf(i) != ToyKind.None);
    private void ReadSteeredWheel()
    {
        if (Classes.Kit == null) return;
        if (Classes.Choosing)
        {
            if (!_steeredWheel) Wheel.Open([null, .. Classes.Carried, .. OrbsToHand], Classes.HandTaken ? InHand : Classes.SwordOut && Classes.InCombat ? Classes.Sword.Item : null);
            _steeredWheel = true;
            Wheel.Point(Classes.LookStick);
        }
        else if (_steeredWheel)
        {
            _steeredWheel = false;
            if (InTown) PickInTown(Wheel.Picked);
            else if (KindOf(Wheel.Picked) is var orb && orb != SpellOrbs.OrbKind.None) EquipOrb(orb);
            else if (ToyOf(Wheel.Picked) is var toy && toy != ToyKind.None) EquipToy(toy);
            else { EquipOrb(SpellOrbs.OrbKind.None); Classes.Hold(Wheel.Picked); }
            Wheel.Close();
        }
    }

    private void Choose(WeaponItem item)
    {
        if (ChooseGear(item)) return;
        if (KindOf(item) is var orb && orb != SpellOrbs.OrbKind.None) { EquipOrb(orb); return; }
        if (ToyOf(item) is var toy && toy != ToyKind.None) { EquipToy(toy); return; }
        EquipOrb(SpellOrbs.OrbKind.None);
        if (item != null) Weapons.Draw(item); else Weapons.Draw(Weapon.None);
    }

    private void HolsterOrDraw()
    {
        if (InHand is { } now) { _last = now; Choose(null); }
        else if (_last != null) Choose(_last);
    }
}

public partial class WeaponWheel : PickWheel
{
    public WeaponItem[] Items { get; private set; } = [];       // null is empty hands, at the top
    public WeaponItem Picked => IsOpen ? Items[Index] : null;

    public void Open(WeaponItem[] items, WeaponItem now)
    {
        Items = items;
        Open([.. items.Select(i => i == null ? "Empty hands" : i.Name)], System.Array.IndexOf(items, now));
    }
}

// Names round a ring. The right stick, or the mouse, points at one
public partial class PickWheel : Control
{
    private const float Inner = 60f, Outer = 150f;

    public bool IsOpen { get; private set; }
    public string[] Names { get; private set; } = [];
    public string[] Notes { get; set; }                         // one for each, shown in the middle
    public int Index { get; private set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    public void Open(string[] names, int now)
    {
        (Names, IsOpen, Visible) = (names, true, true);
        Index = Mathf.Max(0, now);
        QueueRedraw();
    }

    public void Close() => IsOpen = Visible = false;

    // The stick, up being -Y. At rest the pick stays
    public void Point(Vector2 stick)
    {
        if (stick.Length() < 0.5f) return;
        int index = Mathf.PosMod(Mathf.RoundToInt(Mathf.Atan2(stick.X, -stick.Y) / Mathf.Tau * Names.Length), Names.Length);
        if (index == Index) return;
        Index = index;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 middle = Size * 0.5f;
        float each = Mathf.Tau / Names.Length;
        for (int i = 0; i < Names.Length; i++)
        {
            float at = i * each - Mathf.Pi * 0.5f, half = each * 0.5f - 0.03f;
            var color = i == Index ? new Color(0.35f, 0.75f, 1f, 0.85f) : new Color(0.05f, 0.07f, 0.1f, 0.72f);
            DrawArc(middle, (Inner + Outer) * 0.5f, at - half, at + half, 32, color, Outer - Inner, true);
            DrawString(ThemeDB.FallbackFont, middle + Vector2.FromAngle(at) * (Inner + Outer) * 0.5f + new Vector2(-60f, 5f), Names[i], HorizontalAlignment.Center, 120f, 15, i == Index ? Colors.Black : Colors.White);
        }
        if (Notes == null || Index >= Notes.Length) return;
        DrawCircle(middle, Inner - 4f, new(0.05f, 0.07f, 0.1f, 0.72f));
        DrawMultilineString(ThemeDB.FallbackFont, middle + new Vector2(-50f, -12f), Notes[Index], HorizontalAlignment.Center, 100f, 12, 4);
    }
}
