using System;
using System.Threading.Tasks;
using DialogueManagerRuntime;
using Godot;
using Godot.Collections;

namespace ParkourDialogue;

// Talk mode: world paused (unless WorldRuns), mouse visible, balloon focused. Refuses in
// danger (host sets InDanger). Ending restores pause/mouse/HUD exactly.
public partial class DialogueService : Node
{
    public Func<bool> InDanger { get; set; } = () => false;
    public CanvasItem Hud { get; set; }          // hidden during Talk, restored after
    public bool WorldRuns { get; set; }          // nothing is paused: the host keeps the player still and films it
    public bool IsActive { get; private set; }
    public DialogueBalloon Balloon { get; private set; }

    public Func<DialogueLine, string> Marks { get; set; }    // a line as BBCode where it isn't shown the way it is written, or null

    public event Action<DialogueLine, bool> LineShown;       // and whether it answers something the player just picked
    public event Action<char> Spoke;                         // letter by letter
    public event Action Hushed;                              // all of the line is there

    private TaskCompletionSource<string> _choice;

    public async Task<bool> StartTalk(Resource resource, string cue, DialogueState state)
    {
        if (IsActive || resource == null || InDanger()) return false;
        IsActive = true;
        bool wasPaused = GetTree().Paused;
        var wasMouse = Input.MouseMode;
        bool hudWasVisible = Hud?.Visible ?? false;
        if (!WorldRuns) GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (Hud != null) Hud.Visible = false;
        Balloon = new DialogueBalloon { Name = "DialogueBalloon" };
        AddChild(Balloon);
        Balloon.ResponseChosen += id => _choice?.TrySetResult(id);
        Balloon.Spoke += letter => Spoke?.Invoke(letter);
        Balloon.Hushed += () => Hushed?.Invoke();
        Balloon.AdvanceRequested += () => _choice?.TrySetResult(null);
        try
        {
            var states = new Array<Variant> { state };
            string key = cue, chosen = null;
            while (true)
            {
                var line = await DialogueManager.GetNextDialogueLine(resource, key, states);
                if (line == null) break;
                Balloon.ShowLine(line, Marks?.Invoke(line));
                LineShown?.Invoke(line, chosen != null);
                _choice = new TaskCompletionSource<string>();
                chosen = await _choice.Task;
                key = chosen ?? line.NextId;
                if (string.IsNullOrEmpty(key)) break;
            }
        }
        finally
        {
            if (IsInstanceValid(Balloon)) Balloon.QueueFree();
            Balloon = null;
            if (!WorldRuns && IsInsideTree()) GetTree().Paused = wasPaused;
            Input.MouseMode = wasMouse;
            if (Hud != null) Hud.Visible = hudWasVisible;
            IsActive = false;
        }
        return true;
    }
}
