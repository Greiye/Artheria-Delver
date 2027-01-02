using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

// What the player's book shows of these options. The rows stay built as they are in this menu and the book reads them off their controls,
// so every option is kept, saved and applied in one place
public partial class PauseMenu
{
    public static bool OpensBook { get; set; } = true;      // the pause button brings the book, and this menu stays behind it

    // Label is the text beside a slider or a list of choices, Cost the number after a graphics row
    public sealed record Setting(string Group, Control Control, string Says, Label Label = null, Label Cost = null);

    private void Summon() { if (!OpensBook || !FieldBookMenu.Open(Player, "Options")) Open(); }

    // The rows of one category as they would show now, or only of the groups named
    public List<Setting> Settings(string category, params string[] only)
    {
        Refresh();
        var found = new List<Setting>();
        foreach (var child in _categoryOptions[category].GetChildren())
        {
            if (child is not Control { Visible: true } control) continue;
            if (control is VBoxContainer box && _byBox.TryGetValue(box, out var sub)) { if (only.Length == 0 || only.Contains(sub.Name)) Take(sub, box, found); }
            else if (only.Length == 0) One("", control, found);
        }
        return found;
    }

    private static void Take(Subgroup sub, Node from, List<Setting> found)
    {
        foreach (var node in from.GetChildren())
        {
            if (node == sub.Header || node == sub.AdvancedButton) continue;
            if (node == sub.Advanced) Take(sub, node, found);       // folded in the menu; the book has room
            else if (node is Control { Visible: true } row) One(sub.Name, row, found);
        }
    }

    private static void One(string group, Control row, List<Setting> found)
    {
        static string Says(Control of) => of.HasMeta("says") ? of.GetMeta("says").AsString() : of.TooltipText;
        if (row is Button or Label) found.Add(new(group, row, Says(row)));
        else if (row is HBoxContainer && row.GetChildOrNull<Label>(0) is { } label && row.GetChildCount() > 1 && row.GetChild(1) is HSlider or OptionButton)
            found.Add(new(group, row.GetChild<Control>(1), Says(row.GetChild<Control>(1)), label, row.GetChildCount() > 2 ? row.GetChild(2) as Label : null));
    }

    // What a body of this agility and class can do, and how
    public IEnumerable<(MoveInfo Move, string How, string Note, bool Can)> Moves(bool pad)
    {
        var motor = Player.Motor;
        var row = motor.Row;
        foreach (var move in MoveList.All.Append(SlowMove).Where(m => MoveList.Included(m, motor)).Concat(Player.Classes.Kit == null || Player.Classes.HasBelt ? ParkourWeapons.ParkourWeapons.Moves : []))
        {
            int at = MoveList.UnlocksAt(move);
            bool tooLow = row.Rating < at, noMagic = move.Magic && !motor.AllowMagic;
            string note = tooLow ? $"Agility {at}{(motor.AttemptBeyondSkill && !noMagic && move.Needs is not (null or Maneuver.Roll) && move.From == 1 ? ", fails before" : "")}" : noMagic ? "Magic is off" : Limit(move, row);
            yield return (move, MoveList.HowTo(move, pad), note, !tooLow && !noMagic);
        }
    }

    // One of the buttons down the left side, by what it says
    public void Press(string text) => _left.FindChildren("*", "Button", true, false).Cast<Button>().FirstOrDefault(b => b.Text == text)?.EmitSignal(BaseButton.SignalName.Pressed);

    // This menu itself, at one of its groups: for what the book has no page for yet
    public void OpenAt(string group)
    {
        Open();
        var sub = _subgroups.First(g => g.Name == group);
        int index = _groups.FindIndex(g => g.Entry.Text == sub.Category);
        ShowGroup(index);
        (sub.Header.FocusMode == Control.FocusModeEnum.All ? sub.Header : First(index)).GrabFocus();
    }
}
