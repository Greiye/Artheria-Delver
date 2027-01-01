using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Which buttons a class fights with: the fighting layout every class shares, or its own specialized one. A tap of D-pad up changes over
// while weapons are out, and each class keeps the one it had last.
public partial class DemoPlayer
{
    private const string LayoutSection = "layouts";

    // The suites under tests/ press each class's own buttons, so there a class starts with those
    public static bool FightingFirst { get; set; } = !OS.GetCmdlineArgs().Any(a => a.Contains("res://tests/"));

    private static Dictionary<string, Variant> _layouts;
    private string LayoutKey => Classes.Kit.Definition.Name;

    private void RecallLayout()
    {
        if (!Classes.HasFightingLayout) return;
        if (Classes.Shares) { Classes.UseFighting(true); return; }
        _layouts ??= OptionsStore.ReadSection(LayoutSection);
        Classes.UseFighting(_layouts.TryGetValue(LayoutKey, out var kept) ? kept.AsBool() : FightingFirst);
    }

    public static void ForgetLayouts() => OptionsStore.WriteSection(LayoutSection, _layouts = []);

    // Before the class hears its buttons. On a keyboard it is the mode's key
    private void ReadLayout()
    {
        if (Classes.Shares || !Classes.InCombat || !Classes.HasFightingLayout || !Classes.Self.IsAlive) return;
        if (_healTapped || (!_healShared && Input.IsActionJustPressed(ButtonMap.Id("freerun")))) SwapLayout();
    }

    public void SwapLayout()
    {
        if (Classes.Shares || !Classes.HasFightingLayout || Classes.Kit is BardKit { Playing: true }) return;
        Classes.UseFighting(!Classes.Fighting);
        if (Classes.Kit is BoxerKit boxer)
        {
            boxer.FullSpectrumHost = false;     // ReadBoxing takes it up again
            (Classes.Self.Covers, Classes.HostSouthpaw, Classes.Self.LeadLeft) = (null, false, StanceRules.LeadLeft(false));
        }
        _layouts ??= OptionsStore.ReadSection(LayoutSection);
        _layouts[LayoutKey] = Classes.Fighting;
        OptionsStore.WriteSection(LayoutSection, _layouts);
        string said = Classes.Fighting ? "Fighting buttons" : "Specialized buttons";
        Flash(said);
        Classes.Say(said);
    }
}
