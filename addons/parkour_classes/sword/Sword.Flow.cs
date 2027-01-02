using System;
using Godot;

namespace ParkourClasses;

// Two things a steered blow can earn, neither of which changes how it is steered or how fast it comes:
// a riposte, begun right after a parry, and flow, for cuts that keep coming from another side than the last.
public partial class Sword
{
    public static bool Ripostes { get; set; } = true;
    public static bool Flows { get; set; } = true;
    public const float RiposteTime = 0.9f;      // seconds after a parry in which a blow begun is a riposte
    public const float RiposteGain = 0.25f;     // more damage
    public const float FlowTime = 1.2f;         // seconds after a cut landed in which the next may begin
    public const float FlowStep = 0.1f, FlowMost = 0.3f;
    public const float OtherSide = 60f;         // degrees between where two cuts came from, from which they count as from different sides

    public float RiposteLeft { get; private set; }
    public bool IsRiposte { get; private set; }     // the blow under way
    public int Flow { get; private set; }           // steps the blow under way has: 0..3
    public event Action Riposted;                   // one landed
    public event Action<int> Flowed;                // a cut with that many steps landed

    private float _flowLeft;
    private int _chain;
    private Vector2 _last;

    // A guard that is only held in its way doesn't stop a riposte: the player's only, so that a steered block keeps stopping whatever comes at it
    private bool GoesThrough => IsRiposte && Fighter.IsPlayer;
    private float Earned => (IsRiposte ? RiposteGain : 0f) + Flow * FlowStep;
    // Only an edge goes dull: not a mace, a staff or a fist
    private bool HasEdge => Kind is { Cuts: true, Body: null };
    private float Keen => HasEdge ? Fighter.Wear?.Edge(Item.Id) ?? 1f : 1f;
    private void Dulls(float by) { if (HasEdge) Fighter.Wear?.Use(Item.Id, by); }

    // It has just turned a blow aside
    public void Parried() => RiposteLeft = RiposteTime;

    private void Earn(Vector2 from)
    {
        IsRiposte = Ripostes && RiposteLeft > 0f;
        RiposteLeft = 0f;
        bool cut = from != Vector2.Zero;
        Flow = Flows && cut && _flowLeft > 0f && Mathf.RadToDeg(Mathf.Abs(from.AngleTo(_last))) >= OtherSide ? Mathf.Min(_chain + 1, Mathf.RoundToInt(FlowMost / FlowStep)) : 0;
    }

    private void Tally(HitResult result)
    {
        if (result != HitResult.Hit) return;
        Dulls(Wear.PerCut);
        if (IsRiposte) Riposted?.Invoke();
        if (_from == Vector2.Zero) { if (_flowLeft > 0f) _flowLeft = FlowTime; return; }      // a thrust neither adds to it nor ends it
        (_chain, _last, _flowLeft) = (Flow, _from, FlowTime);
        if (Flow > 0) Flowed?.Invoke(Flow);
    }

    private void Cool(float dt)
    {
        RiposteLeft = Mathf.Max(0f, RiposteLeft - dt);
        if ((_flowLeft -= dt) <= 0f) _chain = 0;
    }
}
