using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace DMTool.Core
{
    /// <summary>Sichert den Spielstand, damit nach Neustart oder Absturz alles wieder daliegt.</summary>
    public static class SessionStore
    {
        private sealed class State
        {
            public double StageHeight { get; set; } = 1080;
            public string? MapPath { get; set; }
            public MapPlacement Placement { get; set; }
            public bool FogEnabled { get; set; }
            public int FogWidth { get; set; }
            public int FogHeight { get; set; }
            public string? Fog { get; set; }
            public List<bool> OpenPortals { get; set; } = new();
            public bool Blackout { get; set; }
            public bool Preparing { get; set; }
            public List<ImageState> Images { get; set; } = new();
        }

        private sealed class ImageState
        {
            public string Path { get; set; } = "";
            public bool IsVisible { get; set; }
            public ImagePose Pose { get; set; }
        }

        private static Task _lastSave = Task.CompletedTask;

        private static string FilePath => Path.Combine(Settings.Folder, "session.json");

        /// <summary>Erfasst den Stand sofort und schreibt ihn im Hintergrund.</summary>
        public static Task SaveAsync(TableSession session)
        {
            var scene = session.Draft;
            var alpha = (byte[])scene.Fog.Data.Alpha.Clone();
            var state = new State
            {
                StageHeight = scene.StageHeight,
                MapPath = scene.Map?.Path,
                Placement = scene.Placement,
                FogEnabled = scene.FogEnabled,
                FogWidth = scene.Fog.Data.Width,
                FogHeight = scene.Fog.Data.Height,
                OpenPortals = scene.Map?.Vtt?.Doors.Select(d => d.IsOpen).ToList() ?? new(),
                Blackout = session.IsBlackout,
                Preparing = session.IsPreparing,
                Images = scene.Images.Select(i => new ImageState { Path = i.Path, IsVisible = i.IsVisible, Pose = i.Pose }).ToList()
            };
            // Aneinanderreihen, damit nie ein älterer Stand einen neueren überschreibt
            return _lastSave = _lastSave.ContinueWith(_ =>
            {
                try
                {
                    state.Fog = Pack(alpha);
                    var temp = FilePath + ".tmp";
                    Directory.CreateDirectory(Settings.Folder);
                    File.WriteAllText(temp, JsonSerializer.Serialize(state));
                    File.Move(temp, FilePath, true);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Spielstand nicht gesichert: {ex.Message}");
                }
            }, TaskScheduler.Default);
        }

        /// <summary>Stellt den letzten Stand wieder her. Liefert die Namen nicht mehr lesbarer Dateien.</summary>
        public static async Task<List<string>> RestoreAsync(TableSession session)
        {
            var missing = new List<string>();
            State? state;
            try
            {
                if (!File.Exists(FilePath)) return missing;
                state = JsonSerializer.Deserialize<State>(await File.ReadAllTextAsync(FilePath));
                if (state == null) return missing;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Spielstand nicht lesbar: {ex.Message}");
                return missing;
            }

            // Was beim Beenden noch nicht freigegeben war, darf nach dem Start nicht auf dem Tisch landen
            session.IsBlackout = state.Blackout || state.Preparing;

            MapDocument? map = null;
            if (state.MapPath != null)
            {
                try { map = await MapDocument.LoadAsync(state.MapPath); }
                catch { missing.Add(Path.GetFileName(state.MapPath)); }
            }
            var images = new List<ImageItem>();
            foreach (var i in state.Images)
            {
                try
                {
                    var item = await Task.Run(() => ImageItem.Load(i.Path));
                    item.Pose = i.Pose;
                    item.IsVisible = i.IsVisible;
                    images.Add(item);
                }
                catch { missing.Add(Path.GetFileName(i.Path)); }
            }

            if (map?.Vtt is { } vtt)
                foreach (var (door, open) in vtt.Doors.Zip(state.OpenPortals)) door.IsOpen = open;

            FogLayer? fog = null;
            if (map != null || state.MapPath == null)
            {
                try { fog = new FogLayer(new FogData(state.FogWidth, state.FogHeight, Unpack(state.Fog!))); }
                catch { /* beschädigte Maske: lieber alles verdeckt */ }
            }

            session.Batch(() =>
            {
                session.Draft.StageHeight = state.StageHeight;
                session.SetMap(map, map == null ? default : state.Placement, fog, state.FogEnabled);
                foreach (var i in images) session.Draft.Images.Add(i);
            });
            session.ClearUndo();
            return missing;
        }

        private static string Pack(byte[] data)
        {
            using var target = new MemoryStream();
            using (var zip = new DeflateStream(target, CompressionLevel.Fastest)) zip.Write(data);
            return Convert.ToBase64String(target.ToArray());
        }

        private static byte[] Unpack(string text)
        {
            using var zip = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            using var target = new MemoryStream();
            zip.CopyTo(target);
            return target.ToArray();
        }
    }
}
