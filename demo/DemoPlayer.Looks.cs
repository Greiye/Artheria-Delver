using System;
using Godot;

// How the player looks: which body, and what KORI has on. The closet changes it
public partial class DemoPlayer
{
    public Outfit Outfit { get; set; }
    public int Top { get; set; }            // in Outfits.Tops
    public int Leggings { get; set; }       // in Outfits.Leggings
    public bool HumanOnly { get; set; }     // while riding and the like, which only the human body can

    // Call it after changing any of these, PlayAsDog or the class
    public void Dress()
    {
        Outfits.Wear(Visual, Outfit, Top, Leggings, Classes.Kit?.Definition.Shirt);
        Camera?.Redress();
        bool dog = PlayAsDog && !HumanOnly;
        if (dog && Dog == null) AddChild(Dog = new DogBody { Name = "DogBody", Player = this });
        if (Dog != null) (Dog.Visible, Dog.ProcessMode) = (dog, dog ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled);
        Visual.Visible = !dog;
    }

    // Kept with the pause menu's options
    public void KeepLooks()
    {
        void Keep(string key, Func<int> now, Action<int> set, int count) => OptionsStore.Register("closet." + key, () => now(), v =>
        {
            if (v.AsInt32() is var i && i >= 0 && i < count) { set(i); Dress(); }
        });
        Keep("body", () => PlayAsDog ? 1 : 0, i => PlayAsDog = i == 1, 2);
        Keep("outfit", () => (int)Outfit, i => Outfit = (Outfit)i, Outfits.Names.Length);
        Keep("top", () => Top, i => Top = i, Outfits.Tops.Length);
        Keep("leggings", () => Leggings, i => Leggings = i, Outfits.Leggings.Length);
    }
}
