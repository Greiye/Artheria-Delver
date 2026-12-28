using Godot;

namespace ParkourWeapons;

// What is carried but not in hand, worn on the body: the pistol on the right hip, the knife on the left, the hammer across the back.
public partial class CarrySlots : Node
{
    public ParkourWeapons Weapons { get; init; }
    public bool Shown { get; set; } = true;     // the host's say: a class wears its own things

    private Node3D _pistol, _knife, _hammer;

    public bool Wears(Weapon weapon) => Model(weapon) is { Visible: true };
    private Node3D Model(Weapon weapon) => weapon switch { Weapon.Pistol => _pistol, Weapon.Knife => _knife, Weapon.Hammer => _hammer, _ => null };

    public override void _Process(double delta)
    {
        if (_pistol == null)
        {
            if (Weapons.Skeleton == null) return;
            // The body faces -Z in its own space; the points are metres from the bone
            _pistol = Wear(WeaponModels.Pistol(), "Hips", new(0.215f, -0.05f, 0.02f), new(-Mathf.Pi * 0.45f, 0f, 0f));
            _knife = Wear(WeaponModels.Knife(), "Hips", new(-0.215f, -0.04f, 0.02f), new(-Mathf.Pi * 0.45f, 0f, 0f));
            _hammer = Wear(WeaponModels.Hammer(), "Spine2", new(0.1f, -0.42f, 0.14f), new(Mathf.Pi * 0.5f, 0f, 0.6f));
        }
        Show(Weapon.Pistol);
        Show(Weapon.Knife);
        Show(Weapon.Hammer);
    }

    // Every frame, so without a lambda, which would be made anew each time
    private void Show(Weapon weapon)
    {
        bool worn = false;
        if (Shown && Weapons.Current != weapon)
            foreach (var item in Weapons.Items) worn |= item.Slot == weapon && (weapon != Weapon.Knife || item.Count > 0);
        var model = Model(weapon);
        if (model.Visible != worn) model.Visible = worn;
    }

    private Node3D Wear(Node3D model, string bone, Vector3 at, Vector3 turn)
    {
        var skeleton = Weapons.Skeleton;
        int index = 0;
        for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(bone)) { index = i; break; }
        var holder = new BoneAttachment3D { BoneName = skeleton.GetBoneName(index) };
        skeleton.AddChild(holder);
        holder.AddChild(model);
        // The skeleton is made facing +Z, and in its own scale
        float scale = skeleton.GlobalBasis.Scale.X;
        Transform3D rest = skeleton.GetBoneGlobalRest(index);
        var body = new Basis(Vector3.Up, Mathf.Pi);
        model.Transform = rest.AffineInverse() * new Transform3D(body * Basis.FromEuler(turn) * Basis.FromScale(Vector3.One / scale), rest.Origin + body * at / scale);
        return model;
    }
}
