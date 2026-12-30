using System;
using Godot;
using ParkourMovement;

namespace ParkourWeapons;

// A bow with its own shape and numbers, such as a crafted one. It owns the draw, the arrows and the string; whoever holds it only says how
// far it is drawn. Whoever makes it keeps these up to date.
public sealed class MadeBow
{
    public const float Quick = 0.35f;                       // the draw of a quick shot, out of 1

    public float QuickTime { get; set; } = 0.4f;            // seconds
    public float DrawTime { get; set; } = 0.9f;
    public float Hold { get; set; } = 4.5f;                 // seconds at full draw before the arms give
    public float Sway { get; set; } = 1f;                   // times the usual shot circle
    public bool Room { get; set; } = true;                  // for a full draw when crouched
    public Func<float, Mesh> Shape { get; init; }           // drawn this far: the grip at the origin, the arrow towards -Z, +Y up
    public Func<float, float> Nock { get; init; }           // and how far behind the grip the string is
    public Func<Mesh> Arrow { get; init; }                  // the next one, its nock at the origin. Null when there is none
    public Func<bool> Strung { get; init; }                 // false once the string has worn through
    public Func<float, (float Speed, float Damage)> Power { get; init; }    // of a broadhead, drawn this far
    public Action Shot { get; init; }                       // wears the string
    public Action<Vector3, Vector3, float> Loose { get; init; }     // an arrow of the maker's own: from where, which way, and how far drawn
    public Action NextArrow { get; init; }

    // How far it is drawn after this long: soon enough for a quick shot, then on to a full draw if there is room for one
    public float After(float seconds, bool low)
    {
        float full = low && !Room ? Quick : 1f;
        return Mathf.Min(full, seconds < QuickTime ? Quick * seconds / QuickTime : Quick + (1f - Quick) * (seconds - QuickTime) / Mathf.Max(DrawTime - QuickTime, 0.01f));
    }
}

// Shooting it. Aiming draws and attacking looses; attacking alone draws and lets go with the button, so a tap is a quick shot.
public partial class ParkourWeapons
{
    public float Drawn { get; private set; }                // 0 to 1
    public float Arms { get; private set; } = 1f;           // how fresh the arms are, 0 to 1
    public event Action Loosed;
    public event Action Tired;                              // it was held too long, and the string went back
    public event Action<bool> CantShoot;                    // no string? Otherwise no arrows

    private bool _drawing, _letGo, _byAim, _tired;
    private float _drawTime;

    // Wider for a snap shot, and as the arms tire
    private float BowSpread => Item?.Made?.Bow is { } bow ? bow.Sway * Mathf.Lerp(1.7f, 1f, Drawn) * (2f - Arms) : 1f;

    private void Ease() => (_drawing, _letGo, _drawTime) = (false, false, 0f);

    // With the string being drawn, the weapon buttons pick the other arrow instead
    public bool OtherArrow()
    {
        if (Item?.Made?.Bow is not { } bow || !IsAiming) return false;
        bow.NextArrow?.Invoke();
        return true;
    }

    private void TickBow(float dt)
    {
        if (Item?.Made?.Bow is not { } bow) { Drawn = 0f; return; }
        bool aim = IsAiming, tap = Pressed(AttackAction), hold = InputMap.HasAction(AttackAction) && Input.IsActionPressed(AttackAction);
        if (!aim && !hold) _tired = false;
        if (OnBack || !CanUse) { Ease(); Drawn = 0f; return; }
        if (!_drawing)
        {
            Drawn = Mathf.MoveToward(Drawn, 0f, dt * 9f);
            Arms = Mathf.Min(1f, Arms + dt / 3f);
            if (_cooldown > 0f || _tired || !(aim || tap)) return;
            bool strung = bow.Strung();
            if (!strung || bow.Arrow() == null) { if (tap || Input.IsActionJustPressed(AimAction)) CantShoot?.Invoke(!strung); return; }
            (_drawing, _letGo, _byAim, _drawTime) = (true, tap && aim, aim, 0f);
            return;
        }
        if (aim && !_byAim) _byAim = true;
        if (_byAim ? tap : !hold) _letGo = true;
        if (_byAim && !aim && !_letGo) { Ease(); return; }      // thought better of it
        float before = Drawn;
        _drawTime += dt / (Handling * Fumble);
        Drawn = bow.After(_drawTime, Motor.IsCrouching);
        if (_letGo) Drawn = Mathf.Min(Drawn, Mathf.Max(MadeBow.Quick, before));
        if (_letGo && _drawTime >= bow.QuickTime) { LooseArrow(bow); return; }
        if (Drawn < 1f || (Arms -= dt / bow.Hold) > 0f) return;
        (Arms, _tired) = (0f, true);
        Ease();
        Tired?.Invoke();
    }

    private void LooseArrow(MadeBow bow)
    {
        Vector3 from = Shoulder + (AimPoint - Shoulder).Normalized() * 0.5f, way = Scatter((AimPoint - from).Normalized());
        float drawn = Drawn;
        Ease();
        Drawn = 0f;
        Arms = Mathf.Max(0f, Arms - 0.06f);
        (_cooldown, _hot, _kick) = (0.22f, 0.35f, 1f);
        Sounds?.Play("swing", from, -2f, 1.5f);
        bow.Loose(from, way, drawn);
        bow.Shot();
        Loosed?.Invoke();
    }

    // The bow is in the right hand, as every weapon is, and the left draws
    private void HoldBow(MadeBow bow)
    {
        var arrow = bow.Arrow();
        if (_arrow.Visible = _drawing && _raise > 0.5f && arrow != null) (_arrow.Mesh, _arrow.Position) = (arrow, new Vector3(0.012f, 0.012f, bow.Nock(Drawn)));
        _made.Transform = _knifeGrip;
        bool low = Motor.IsCrouching && _raise <= 0f;
        _low = Mathf.MoveToward(_low, low ? 1f : 0f, (float)GetProcessDeltaTime() * 6f);
        if (_raise <= 0f && _low <= 0f) return;
        Transform3D eyes = Camera.GlobalTransform.Orthonormalized();
        Vector3 shoulder = Shoulder.Lerp(eyes * new Vector3(0.2f, -0.22f, 0f), FirstPerson), aim = (AimPoint - shoulder).Normalized(), right = aim.Cross(Vector3.Up).Normalized();
        Vector3 front = Skeleton.GlobalBasis.Z.Normalized();
        float up = Mathf.SmoothStep(0f, 1f, _raise), weight = Mathf.Max(up, _low);
        Vector3 wrist = shoulder + (aim * 0.96f - right * 0.12f) * _arm + aim * _kick * 0.02f, ready = Shoulder + front * _arm * 0.6f + Vector3.Down * 0.2f;
        wrist = ready.Lerp(wrist, up);
        aim = (front - Vector3.Up * 0.35f).Normalized().Slerp(aim, up).Normalized();
        Vector3 thumb = (Vector3.Up + aim.Cross(Vector3.Up).Normalized() * 0.22f).Normalized();       // canted a little
        thumb = (thumb - aim * thumb.Dot(aim)).Normalized();
        Ik.Right = new HandIK.Hand { Target = wrist, Weight = weight, Aim = aim, Up = thumb, AimWeight = weight, Reach = 0.12f + 0.23f * FirstPerson };
        float pull = _drawing ? 1f : Mathf.Min(1f, Drawn * 3f);
        if (up <= 0f || pull <= 0f) return;
        Vector3 fingers = wrist + aim * 0.09f - aim * bow.Nock(Drawn);
        Ik.Left = new HandIK.Hand { Target = fingers - aim * 0.1f, Weight = up * pull, Aim = aim, Up = thumb, AimWeight = up * pull, Reach = 0.2f, Joint = Vector3.Up * 0.2f - right };
    }
}
