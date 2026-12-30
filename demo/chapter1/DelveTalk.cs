using System;
using System.Threading.Tasks;
using Godot;
using ParkourDialogue;

// What Project Delve's talks may ask and do, on top of what every talk can: the shop, the loan and the pay.
public partial class DelveTalk : DialogueState
{
    [Export] public int Rate { get; set; }          // what he'd lend: 0 a torch, 1 and a rope, 2 and a grapple
    [Export] public int Pushes { get; set; }

    public event Action<string> Bought;
    public event Action<int> Agreed;
    public string Picked { get; private set; } = "";

    public Task Pick(string ware)
    {
        Picked = ware;
        SetFlag("bought");
        return Task.CompletedTask;
    }

    // Asking for more: a harder check, and the worse of the two sticks
    public Task Push()
    {
        Pushes++;
        Rate = (int)Chapter1Rules.Push(Charisma, (Chapter1Rules.Tier)Rate);
        return Task.CompletedTask;
    }

    public Task Agree(int tier) { Agreed?.Invoke(tier); return Task.CompletedTask; }

    public Task Spend(string what)
    {
        Gold = Math.Max(0, Gold - Chapter1Rules.HubPrice(what));
        Bought?.Invoke(what);
        return Task.CompletedTask;
    }
}
