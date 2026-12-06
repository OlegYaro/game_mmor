using Godot;

namespace Game.Cinema;

/// <summary>
/// The family album («Альбом рода», VIS-34): at a peak moment (a new era, a beaten raid) and at the photo mode's «Снимок» it takes
/// a frame of the world without the interface — every interface layer is hidden for one drawn frame, the frame is read back, the
/// layers come back — cuts it to 16:9, scales it to <see cref="AlbumRules.Width"/>×<see cref="AlbumRules.Height"/> and writes a PNG
/// into the game's album folder next to the saves (<see cref="AlbumRules"/>). The chronicle's tab «Альбом» lists the pictures.
/// Nothing here enters a save or the simulation. Without a picture to read (the headless smoke run) a request is only counted.
/// </summary>
public partial class PhotoAlbum : Node
{
    private readonly List<AlbumShot> _shots = [];
    private readonly Queue<long> _requests = new();
    private bool _busy;

    /// <summary>The album folder of the running game, or empty (no save directory).</summary>
    public string Folder { get; private set; } = string.Empty;

    /// <summary>The pictures of the running game up to its tick, oldest first.</summary>
    public IReadOnlyList<AlbumShot> Shots => _shots;

    /// <summary>Pictures written since the start.</summary>
    public int Saved { get; private set; }

    /// <summary>Requests that gave no picture (no frame to read, a write that failed).</summary>
    public int Failed { get; private set; }

    /// <summary>Grows whenever the list of pictures changed (the chronicle pane rebuilds its tab on a change).</summary>
    public int Version { get; private set; }

    /// <summary>True while a frame is being taken (the interface is hidden for it).</summary>
    public bool IsCapturing => _busy;

    /// <summary>True when the renderer draws nothing to read back (the headless smoke run).</summary>
    public static bool CanCapture => DisplayServer.GetName() != "headless";

    /// <summary>Opens the album of a game: <paramref name="folder"/> (empty for none), listing the pictures up to <paramref name="upTo"/>.</summary>
    public void Open(string folder, long upTo)
    {
        Folder = folder;
        _requests.Clear();
        _shots.Clear();
        if (folder.Length > 0 && System.IO.Directory.Exists(folder))
        {
            try
            {
                _shots.AddRange(AlbumRules.List(System.IO.Directory.GetFiles(folder), upTo));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"Cinema: the album {folder} could not be read ({e.Message}).");
            }
        }

        Version++;
    }

    /// <summary>Asks for a picture of the world at <paramref name="tick"/>; it is taken on one of the next frames.</summary>
    public void Request(long tick)
    {
        if (Folder.Length == 0)
        {
            return;
        }

        if (!CanCapture)
        {
            Failed++;
            return;
        }

        _requests.Enqueue(tick);
    }

    public override void _Process(double delta)
    {
        if (!_busy && _requests.Count > 0)
        {
            _ = Capture(_requests.Dequeue());
        }
    }

    /// <summary>
    /// Cuts <paramref name="frame"/> to 16:9, scales it to the album size and writes it as the next picture of
    /// <paramref name="tick"/>. Returns the path, or null (no frame, no folder, the write failed).
    /// </summary>
    public string? Save(Image? frame, long tick)
    {
        if (frame is null || frame.IsEmpty() || Folder.Length == 0)
        {
            Failed++;
            return null;
        }

        (int x, int y, int w, int h) = AlbumRules.Crop(frame.GetWidth(), frame.GetHeight());
        Image picture = frame.GetRegion(new Rect2I(x, y, w, h));
        picture.Resize(AlbumRules.Width, AlbumRules.Height, Image.Interpolation.Lanczos);
        try
        {
            System.IO.Directory.CreateDirectory(Folder);
            int index = AlbumRules.NextIndex(_shots, tick);
            string path = System.IO.Path.Combine(Folder, AlbumRules.FileName(tick, index));
            while (System.IO.File.Exists(path))
            {
                // A file of a forgotten future (a save loaded from before it) keeps its place.
                path = System.IO.Path.Combine(Folder, AlbumRules.FileName(tick, ++index));
            }

            Error result = picture.SavePng(path);
            if (result != Error.Ok)
            {
                Failed++;
                GD.PushWarning($"Cinema: the picture {path} could not be written ({result}).");
                return null;
            }

            _shots.Add(new AlbumShot(tick, index, path));
            if (_shots.Count > AlbumRules.Limit)
            {
                _shots.RemoveAt(0);
            }

            Saved++;
            Version++;
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Failed++;
            GD.PushWarning($"Cinema: the album {Folder} could not be written ({e.Message}).");
            return null;
        }
    }

    /// <summary>
    /// Hides every interface layer under <paramref name="root"/> that is shown now (the canvas layers drawn over the world: the HUD,
    /// the toasts, the letters, the scene's bars and title, the photo mode's own bar) and returns them, to be shown again.
    /// </summary>
    public static List<CanvasLayer> HideInterface(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);
        List<CanvasLayer> hidden = [];
        Collect(root, hidden);
        return hidden;
    }

    /// <summary>Shows again the layers <see cref="HideInterface"/> hid.</summary>
    public static void ShowInterface(List<CanvasLayer> hidden)
    {
        ArgumentNullException.ThrowIfNull(hidden);
        foreach (CanvasLayer layer in hidden)
        {
            if (IsInstanceValid(layer))
            {
                layer.Visible = true;
            }
        }

        hidden.Clear();
    }

    private static void Collect(Node node, List<CanvasLayer> hidden)
    {
        if (node is CanvasLayer { Visible: true, FollowViewportEnabled: false } layer && layer.Layer > 0)
        {
            // No return: a layer nested under another (the letters under the director) is a layer of its own.
            layer.Visible = false;
            hidden.Add(layer);
        }

        foreach (Node child in node.GetChildren())
        {
            Collect(child, hidden);
        }
    }

    // One frame without the interface: hide, let the renderer draw, read the frame back, show again, write.
    private async Task Capture(long tick)
    {
        _busy = true;
        List<CanvasLayer> hidden = HideInterface(GetTree().Root);
        Image? frame = null;
        try
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            frame = GetViewport().GetTexture()?.GetImage();
        }
        finally
        {
            ShowInterface(hidden);
            _busy = false;
        }

        Save(frame, tick);
    }
}
