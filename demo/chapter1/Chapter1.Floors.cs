using System.Collections.Generic;
using Godot;

// What stands on a flagstone goes down with it when it breaks, and is back up when the floor is whole again
public partial class Chapter1
{
    private readonly Dictionary<Node3D, float> _sunk = [];

    private void WatchFloors()
    {
        StoneFloor.Broke += Sink;
        StoneFloor.Mended += Rise;
        TreeExiting += () => { StoneFloor.Broke -= Sink; StoneFloor.Mended -= Rise; };
    }

    private void Sink(Vector3 top, float reach)
    {
        LoseTraps(top, reach);
        Vector3 at = ToLocal(top);
        foreach (var child in GetChildren())
        {
            if (child is not Node3D node || node == Guardian || node == _artifact || _sunk.ContainsKey(node) || node.SceneFilePath == "" && !node.Name.ToString().StartsWith("Sign")) continue;
            Vector3 off = node.Position - at;
            if (Mathf.Max(Mathf.Abs(off.X), Mathf.Abs(off.Z)) > reach || off.Y is < -0.3f or > 1.5f) continue;
            _sunk[node] = node.Position.Y;
            node.CreateTween().TweenProperty(node, "position:y", node.Position.Y - StoneFloor.Deep, 0.4f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        }
    }

    private void Rise()
    {
        foreach (var (node, y) in _sunk) if (IsInstanceValid(node)) node.CreateTween().TweenProperty(node, "position:y", y, 0.1f);
        _sunk.Clear();
        MendTraps();
    }
}
