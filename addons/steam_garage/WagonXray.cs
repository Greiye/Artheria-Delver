using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SteamWagon;

namespace SteamGarage;

// Draws the wagon's parts for somebody working on it: glass where one should see through, coloured by condition, the missing ones faintly
public sealed class WagonXray
{
    public enum Mode { Off, Body, Deep }        // as it is; through cab, bed and wheels; through boiler, cylinders and tank as well
    public static readonly Color Good = new(0.15f, 0.95f, 0.55f), Worn = new(1f, 0.72f, 0.1f), Bad = new(1f, 0.16f, 0.12f), Picked = new(1f, 0.8f, 0.25f);

    private static readonly HashSet<string> Casings = ["boiler", "smokebox", "firebox", "engine", "tank"], Inside = ["tubes", "grate", "valves", "piston_l", "piston_r"];
    private readonly Shader Glass = GD.Load<Shader>("res://addons/steam_garage/xray/xray_glass.gdshader"), Overlay = GD.Load<Shader>("res://addons/steam_garage/xray/part_overlay.gdshader");

    private readonly Wagon _wagon;
    private readonly WagonCondition _parts;
    private readonly WagonInsides _insides;
    private readonly List<MeshInstance3D> _body;
    private readonly Dictionary<MeshInstance3D, (Material Look, GeometryInstance3D.ShadowCastingSetting Shadow)> _own = new();
    private readonly Dictionary<string, (ShaderMaterial Glass, ShaderMaterial Overlay)> _looks = new();
    private readonly ShaderMaterial _shell = new();
    private float _sweep = 1f;

    public Mode View { get; private set; }
    public string Selected { get; set; }
    public string Hovered { get; set; }
    public string Handling { get; set; }        // being put on now: drawn solid
    public string Sliding { get; set; }         // on its way on or off: something else draws it
    public IReadOnlyList<MeshInstance3D> Body => _body;

    public WagonXray(Wagon wagon, WagonCondition parts)
    {
        (_wagon, _parts, _insides) = (wagon, parts, wagon.Model.GetNode<WagonInsides>("Insides"));
        var mine = parts.Meshes.Values.SelectMany(m => m).ToHashSet();
        _body = wagon.Model.Parts.Values.Where(m => !mine.Contains(m)).ToList();
        foreach (var mesh in _body.Concat(mine)) _own[mesh] = (mine.Contains(mesh) && mesh != wagon.Model.Parts["fire"] ? null : mesh.MaterialOverride, mesh.CastShadow);
        _shell.Shader = Glass;
        _shell.SetShaderParameter("tint", new Color(0.25f, 0.65f, 1f));
        _shell.SetShaderParameter("edge", 0.3f);
        foreach (string id in _parts.All.Keys)
        {
            _looks[id] = (new() { Shader = Glass }, new() { Shader = Overlay });
            _looks[id].Glass.SetShaderParameter("edge", Shell(id) ? 0.42f : 0.7f);
        }
        parts.Showing = true;
        Refresh();
    }

    private static bool Shell(string id) => id.StartsWith("wheel_") || id == "hood";      // seen through in both views
    public static Color ColorOf(float health) => health >= 0.9f ? Good : health > 0.6f ? Worn.Lerp(Good, (health - 0.6f) / 0.3f) : Bad.Lerp(Worn, Mathf.Max(0f, health - 0.2f) / 0.4f);

    public void Look(Mode view)
    {
        if (View == Mode.Off && view != Mode.Off) _sweep = 0f;
        View = view;
        Refresh();
    }

    // True where a click should reach what is behind it
    public bool IsGlass(string id) => !_parts.Fitted(id) || (View != Mode.Off && id != Selected && (Shell(id) || (Casings.Contains(id) && (View == Mode.Deep || (Selected != null && Inside.Contains(Selected))))));

    public void Refresh()
    {
        bool on = View != Mode.Off;
        foreach (var mesh in _body) (mesh.MaterialOverride, mesh.CastShadow) = (on ? _shell : _own[mesh].Look, on ? GeometryInstance3D.ShadowCastingSetting.Off : _own[mesh].Shadow);
        foreach (string id in _parts.All.Keys) Draw(id, on);
        _insides.Water.Visible = on && _parts.Fitted("boiler") && IsGlass("boiler");
    }

    private void Draw(string id, bool on)
    {
        bool fitted = _parts.Fitted(id) || id == Handling, picked = id == Selected || id == Hovered;
        float now = _parts.Now(id);
        var (glass, overlay) = _looks[id];
        Material look = null;
        if (!fitted)
        {
            glass.SetShaderParameter("tint", picked ? Picked : new Color(0.35f, 0.7f, 1f));
            glass.SetShaderParameter("pulse", id == Selected ? 0.8f : 0f);
            glass.SetShaderParameter("fill", picked ? 0.05f : 0.015f);
            look = glass;
        }
        else if (on && id != Handling && IsGlass(id))
        {
            glass.SetShaderParameter("tint", picked ? Picked : ColorOf(now));
            glass.SetShaderParameter("pulse", 0f);
            glass.SetShaderParameter("fill", 0.012f);
            look = glass;
        }
        overlay.SetShaderParameter("wear", Mathf.Clamp(1f - now / 0.85f, 0f, 1f));
        overlay.SetShaderParameter("glow", ColorOf(now));
        overlay.SetShaderParameter("glow_amount", on ? 0.75f : 0f);
        overlay.SetShaderParameter("mark_amount", picked ? id == Selected ? 1f : 0.6f : 0f);
        foreach (var mesh in _parts.Meshes[id])
        {
            mesh.Visible = id != Sliding;
            mesh.MaterialOverride = look ?? _own[mesh].Look ?? _parts.Look(id);
            mesh.MaterialOverlay = look != null || !(on || picked || now < 0.85f) ? null : overlay;
            mesh.CastShadow = look != null ? GeometryInstance3D.ShadowCastingSetting.Off : _own[mesh].Shadow;
        }
    }

    public void Tick(float dt)
    {
        _insides.Show(_wagon);
        if (_sweep > 1f) return;
        _sweep += dt / 0.9f;
        _shell.SetShaderParameter("sweep", Mathf.Min(_sweep, 1f));
        _shell.SetShaderParameter("nose", _wagon.ToGlobal(new(0f, 0f, -3f)));
        _shell.SetShaderParameter("way", _wagon.GlobalBasis.Z);
        _shell.SetShaderParameter("reach", 6.5f);
    }

    // The wagon as it was, less what is still off it
    public void Done()
    {
        foreach (var (mesh, own) in _own) if (GodotObject.IsInstanceValid(mesh)) (mesh.MaterialOverride, mesh.MaterialOverlay, mesh.CastShadow) = (own.Look, null, own.Shadow);
        if (!GodotObject.IsInstanceValid(_insides) || !GodotObject.IsInstanceValid(_parts)) return;
        foreach (var meshes in _insides.Parts.Values) foreach (var mesh in meshes) mesh.Visible = false;
        _insides.Water.Visible = false;
        _parts.Showing = false;
        _parts.Apply();
    }
}
