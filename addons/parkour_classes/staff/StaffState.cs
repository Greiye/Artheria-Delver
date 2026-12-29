using Godot;

namespace ParkourClasses;

// What a two-handed staff is doing beyond the blows struck with it, for StaffArms to draw. Any kit, or a single skill, can carry one.
public interface IStaffUser { StaffState Staff { get; } }

// What is on the far end of it. The moves stay the same
public enum StaffTip { None, Spear, Hammer }

public sealed class StaffState
{
    public const float PlantedTime = 0.42f;

    public Vector3 Planted { get; private set; }        // where its end stands during a vault, in the world
    public float PlantedFor { get; private set; }       // seconds more it stays there
    public float Twirling { get; set; }                 // seconds more it spins in front

    public StaffTip Tip { get; set; }

    public void Plant(Vector3 at) => (Planted, PlantedFor, Twirling) = (at, PlantedTime, 0f);
    public void Rest() => (PlantedFor, Twirling) = (0f, 0f);
    public void Tick(float dt) => (PlantedFor, Twirling) = (Mathf.Max(0f, PlantedFor - dt), Mathf.Max(0f, Twirling - dt));
}
