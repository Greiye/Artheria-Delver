using System;
using System.Threading.Tasks;
using DialogueManagerRuntime;
using Godot;
using Godot.Collections;

namespace ParkourDialogue;

// Talk mode: world paused, mouse visible, balloon focused. Refuses in
// danger (host sets InDanger). Ending restores pause/mouse/HUD exactly.
public partial class DialogueService : Node
{
    public Func<bool> InDanger { get; set; } = () => false;
    public CanvasItem Hud { get; set; }          // hidden during Talk, restored after
    public bool IsActive { get; private set; }
    public DialogueBalloon Balloon { get; private set; }

    private TaskCompletionSource<string> _choice;

    public async Task<bool> StartTalk(Resource resource, string cue, DialogueState state)
    {
        if (IsActive || resource == null || InDanger()) return false;
        IsActive = true;
        bool wasPaused = GetTree().Paused;
        var wasMouse = Input.MouseMode;
        bool hudWasVisible = Hud?.Visible ?? false;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (Hud != null) Hud.Visible = false;
        Balloon = new DialogueBalloon { Name = "DialogueBalloon" };
        AddChild(Balloon);
        Balloon.ResponseChosen += id => _choice?.TrySetResult(id);
        Balloon.AdvanceRequested += () => _choice?.TrySetResult(null);
        try
        {
            var states = new Array<Variant> { state };
            string key = cue;
            while (true)
            {
                var line = await DialogueManager.GetNextDialogueLine(resource, key, states);
                if (line == null) break;
                Balloon.ShowLine(line);
                _choice = new TaskCompletionSource<string>();
                string chosen = await _choice.Task;
                key = chosen ?? line.NextId;
                if (string.IsNullOrEmpty(key)) break;
            }
        }
        finally
        {
            Balloon.QueueFree();
            Balloon = null;
            GetTree().Paused = wasPaused;
            Input.MouseMode = wasMouse;
            if (Hud != null) Hud.Visible = hudWasVisible;
            IsActive = false;
        }
        return true;
    }
}
