using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Throwing something with the weapon still up. While LT steers, LB held readies what is next in the other hand and gives it the right stick: in the middle it goes
// to whoever is faced, up further, down nearer, and out to the sides. LB let go throws, LT let go first thinks better of it.
// The item button taps through what there is. Held, it is the host's wheel.
public partial class ClassController
{
    public const string ItemAction = "shared_item";
    public Throwables Items { get; set; }               // null for who has none
    public bool ItemTapTaken { get; set; }              // by the host, for a tool of its own on the same button
    public bool Throwing { get; private set; }
    public float Threw { get; private set; }            // seconds the hand is still out after one
    public Vector3 ThrowsTo { get; private set; }
    public Vector3 ThrowsFrom => Self.Body.GlobalTransform * new Vector3(-0.35f, 1.6f, -0.2f);
    public Func<bool> OwnInHand { get; set; }           // the host's: something of its own is in the throwing hand, and that is what goes
    public Action<Vector3, Vector3> ThrowOwn { get; set; }      // from there, at that speed
    public event Action<string> ItemSaid;

    public const float ThrowNearest = 1.5f, ThrowFurthest = 13f, ThrowAhead = 6f, ThrowAside = 50f;       // metres, and degrees
    public const float HoldForItems = 0.25f;
    private float _itemHeld = -1f;
    public bool ChoosingItem => _itemHeld >= HoldForItems;

    public static void BindItems() => PadLayout.Register(ItemAction, JoyButton.DpadLeft, key: Key.Key5);

    private void TickItems(float dt)
    {
        Threw = Mathf.Max(0f, Threw - dt);
        if (Items == null || !Shares || !InCombat) { (Throwing, _itemHeld) = (false, -1f); return; }
        if (!BladeHeld && Input.IsActionJustPressed(ItemAction)) _itemHeld = 0f;
        else if (_itemHeld >= 0f)
        {
            if (BladeHeld) _itemHeld = -1f;
            else if (Input.IsActionPressed(ItemAction)) _itemHeld += dt;
            else
            {
                if (_itemHeld < HoldForItems && !ItemTapTaken) { Items.Next(); ItemSaid?.Invoke($"{Items.Now.Name} {Items.Count(Items.Index)}"); }
                _itemHeld = -1f;
            }
        }

        StringName button = IdOf(PadSlot.LB);
        if (!Throwing)
        {
            if (!BladeHeld || !Input.IsActionJustPressed(button) || Sword.IsBusy || Off.IsBusy || LimbsBusy || !Able) return;
            if (!Items.HasAny && OwnInHand?.Invoke() != true) { ItemSaid?.Invoke($"No {Items.Now.Plural} left"); return; }
            if (Self.LimpArms == 2) { ItemSaid?.Invoke("No arm to throw with"); return; }
            (Throwing, _mouseSpot) = (true, Vector2.Zero);
        }
        if (!BladeHeld || !Able) { Throwing = false; return; }
        Vector2 stick = LookStick.Length() > 0.15f ? LookStick : _byMouse ? _mouseSpot * new Vector2(1f, -1f) : Vector2.Zero;
        Vector3 from = Self.Body.GlobalPosition, to = Target != null ? (Target.Body.GlobalPosition - from) with { Y = 0f } : Self.Facing * ThrowAhead;
        float far = to.Length(), up = -stick.Y;
        far = Mathf.Clamp(up > 0f ? Mathf.Lerp(far, ThrowFurthest, up) : Mathf.Lerp(far, ThrowNearest, -up), ThrowNearest, ThrowFurthest);
        Vector3 at = from + to.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(-stick.X * ThrowAside)) * far;
        if (Target != null && stick == Vector2.Zero) at.Y = Target.Body.GlobalPosition.Y;
        ThrowsTo = Area.Floor(Self, at, 2f, 8f);
        if (Input.IsActionPressed(button)) return;
        Throwing = false;
        Threw = 0.3f;
        Sound("swing", Chest, -8f, 1.3f);
        if (OwnInHand?.Invoke() == true) ThrowOwn?.Invoke(ThrowsFrom, Throwables.SpeedTo(ThrowsFrom, ThrowsTo + Vector3.Up * 0.05f));
        else Items.Throw(Self, ThrowsFrom, Throwables.SpeedTo(ThrowsFrom, ThrowsTo + Vector3.Up * 0.05f), (name, where) => Sound(name, where, 0f, 1f));
    }
}
