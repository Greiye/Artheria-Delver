using Godot;
using ParkourClasses;
using ParkourWeapons;

// The torch: on the items page of the wheel beside what is worn. HeldTorch does the rest
public partial class DemoPlayer
{
    public HeldTorch Torch { get; private set; }
    public float Darkness { get; set; }         // 0 daylight to 1: the place says how dark it is where the player stands
    private const string TorchId = "gear_torch";

    private void SetUpTorch()
    {
        AddChild(Torch = new HeldTorch { Name = "HeldTorch", Player = this });
        SwordArms.OffHandBusy = () => Torch.Now == HeldTorch.Where.Hand;
        Classes.OwnInHand = () => Torch.Now == HeldTorch.Where.Hand;
        Classes.ThrowOwn = Torch.Throw;
    }

    private bool ChooseTorch(WeaponItem item)
    {
        if (item?.Id != TorchId) return false;
        if (Torch.Carried) { Torch.PutAway(); Flash("Torch put away"); }
        else if (IsSwimming) Flash("No torch in the water");
        else { Torch.Raise(); Flash("Torch out"); }
        NameGear();
        return true;
    }
}
