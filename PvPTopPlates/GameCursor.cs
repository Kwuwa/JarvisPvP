using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace PvPTopPlates;

/// <summary>
/// The game's own magnifier cursor over clickable plates. The game keeps its cursors as Windows cursor resources in
/// its executable, in three sizes for the cursor size option: arrow 139 / 157 / 174 and magnifier 132 / 159 / 176
/// (64, 128 and 256 px images). While the mouse is over a plate the magnifier of the size in use is set directly,
/// Dalamud is told not to replace it with its arrow (ImGui NoMouseCursorChange) and the game's cursor type is Search,
/// so a cursor update by the game shows the magnifier too. When the mouse leaves, the arrow comes back at once.
/// Nothing is copied: the cursors are read from the running game.
/// </summary>
internal static unsafe class GameCursor
{
    private static readonly int[] ArrowIds = { 139, 157, 174 };
    private static readonly int[] MagnifierIds = { 132, 159, 176 };
    private static readonly int[] Sizes = { 64, 128, 256 };

    private static readonly Dictionary<IntPtr, int> SizeOfHandle = new();
    private static readonly IntPtr[] Arrows = new IntPtr[3];
    private static readonly IntPtr[] Magnifiers = new IntPtr[3];
    private static bool loaded;
    private static int sizeIndex;
    private static bool active;
    private static bool flagSet;
    private static bool warned;
    private static int handBack;          // frames left in which the cursor is handed back to the game (see Leave)

    /// <summary>Called every frame; <paramref name="overPlate"/> = the mouse is over a clickable plate.</summary>
    public static void Update(bool overPlate)
    {
        try
        {
            var io = ImGui.GetIO();

            // A held button over the world turns the camera: the game hides the cursor and pins it in place. Touch
            // nothing then, or a plate passing under the pinned cursor would make it flicker into view.
            if (!io.WantCaptureMouse && AnyButtonDown())
            {
                handBack = 0;
                return;
            }

            if (!overPlate)
            {
                if (active)
                    Leave(io);
                if (handBack > 0)
                {
                    handBack--;
                    ShowWhatIsUnder(io);
                }
                else if (!io.WantCaptureMouse)
                {
                    // learn the size in use from the game's own cursor while no plugin window has the mouse
                    LearnSize();
                }

                return;
            }

            handBack = 0;

            Load();
            if (!flagSet && !io.ConfigFlags.HasFlag(ImGuiConfigFlags.NoMouseCursorChange))
            {
                io.ConfigFlags |= ImGuiConfigFlags.NoMouseCursorChange;
                flagSet = true;
            }

            SetGameType(AtkCursor.CursorType.Search);
            if (Magnifiers[sizeIndex] != IntPtr.Zero)
                SetCursor(Magnifiers[sizeIndex]);
            active = true;
        }
        catch (Exception exception)
        {
            if (!warned)
                UiLog.Warn("Cursor update failed.", exception);
            warned = true;
        }
    }

    /// <summary>Puts everything back (plugin unload).</summary>
    public static void Reset()
    {
        if (active)
            Leave(ImGui.GetIO());
        handBack = 0;
    }

    /// <summary>
    /// The mouse left the plate: for half a second the cursor shows what is really under it now (the magnifier over a
    /// character, the game's mouse-over target; the arrow elsewhere), then the game shows its own again.
    /// </summary>
    private static void Leave(ImGuiIOPtr io)
    {
        if (flagSet)
        {
            io.ConfigFlags &= ~ImGuiConfigFlags.NoMouseCursorChange;
            flagSet = false;
        }

        active = false;
        handBack = 30;
        ShowWhatIsUnder(io);
    }

    private static void ShowWhatIsUnder(ImGuiIOPtr io)
    {
        if (io.WantCaptureMouse)
            return;                                   // over a plugin window: Dalamud shows its own cursor
        var overCharacter = Plugin.TargetManager.MouseOverTarget != null;
        SetGameType(overCharacter ? AtkCursor.CursorType.Search : AtkCursor.CursorType.Arrow);
        var cursor = overCharacter ? Magnifiers[sizeIndex] : Arrows[sizeIndex];
        if (cursor != IntPtr.Zero)
            SetCursor(cursor);
    }

    private static void SetGameType(AtkCursor.CursorType type)
    {
        var stage = AtkStage.Instance();
        if (stage != null)
            stage->AtkCursor.SetCursorType(type, true);
    }

    private static void Load()
    {
        if (loaded)
            return;
        loaded = true;
        var module = GetModuleHandle(IntPtr.Zero);
        for (var i = 0; i < 3; i++)
        {
            Arrows[i] = LoadImage(module, ArrowIds[i], ImageCursor, 0, 0, LoadShared);
            Magnifiers[i] = LoadImage(module, MagnifierIds[i], ImageCursor, 0, 0, LoadShared);
        }
    }

    /// <summary>The size of the game cursor shown now (64, 128 or 256 px) picks the matching magnifier.</summary>
    private static void LearnSize()
    {
        var info = new CursorInfo { Size = sizeof(CursorInfo) };
        if (!GetCursorInfo(ref info) || info.Cursor == IntPtr.Zero)
            return;

        if (!SizeOfHandle.TryGetValue(info.Cursor, out var size))
        {
            size = 0;
            if (GetIconInfo(info.Cursor, out var icon))
            {
                var bitmap = icon.Color != IntPtr.Zero ? icon.Color : icon.Mask;
                if (GetObject(bitmap, sizeof(Bitmap), out var data) != 0)
                    size = data.Width;
                if (icon.Color != IntPtr.Zero)
                    DeleteObject(icon.Color);
                if (icon.Mask != IntPtr.Zero)
                    DeleteObject(icon.Mask);
            }

            if (SizeOfHandle.Count > 64)
                SizeOfHandle.Clear();
            SizeOfHandle[info.Cursor] = size;
        }

        var index = Array.IndexOf(Sizes, size);
        if (index >= 0)
            sizeIndex = index;
    }

    /// <summary>
    /// The mouse is the game's and over the 3D world: the game window is in front and no game window (party list,
    /// hotbar, chat) is under the mouse.
    /// </summary>
    public static bool GameHasMouse()
    {
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
            return false;
        GetWindowThreadProcessId(foreground, out var process);
        if (process != (uint)Environment.ProcessId)
            return false;

        var stage = AtkStage.Instance();
        return stage == null || stage->AtkCollisionManager == null || stage->AtkCollisionManager->IntersectingAddon == null;
    }

    /// <summary>The left button is held (the primary one: Windows can swap the buttons).</summary>
    public static bool LeftButtonDown()
    {
        var key = GetSystemMetrics(SwapButtons) != 0 ? 0x02 : 0x01;
        return (GetAsyncKeyState(key) & 0x8000) != 0;
    }

    /// <summary>Any of the left, right or middle buttons is held.</summary>
    private static bool AnyButtonDown() =>
        (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0 || (GetAsyncKeyState(0x04) & 0x8000) != 0;

    // ------------------------------------------------------------------ Win32

    private const int SwapButtons = 23;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    private const uint ImageCursor = 2;
    private const uint LoadShared = 0x8000;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo
    {
        public int Size;
        public int Flags;
        public IntPtr Cursor;
        public Point Position;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int IsIcon;
        public int HotspotX;
        public int HotspotY;
        public IntPtr Mask;
        public IntPtr Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public IntPtr Bits;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetModuleHandle(IntPtr name);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadImage(IntPtr instance, nint name, uint type, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr SetCursor(IntPtr cursor);

    [DllImport("user32.dll")]
    private static extern bool GetCursorInfo(ref CursorInfo info);

    [DllImport("user32.dll")]
    private static extern bool GetIconInfo(IntPtr icon, out IconInfo info);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr handle, int size, out Bitmap bitmap);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);
}
