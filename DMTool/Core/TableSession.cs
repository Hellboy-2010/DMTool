using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DMTool.Core
{
    /// <summary>
    /// Hält zwei Stände: <see cref="Draft"/> bearbeitet der Spielleiter, <see cref="Live"/> sehen die Spieler.
    /// Im Live-Modus folgt Live sofort, im Vorbereiten-Modus erst mit <see cref="Publish"/>.
    /// </summary>
    public sealed class TableSession
    {
        private const int MaxUndo = 60;
        private static readonly int PendingColor = unchecked((int)0x6E564320); // Ocker, vormultipliziert

        private readonly Stack<(Action Undo, Action Redo)> _undo = new();
        private readonly Stack<(Action Undo, Action Redo)> _redo = new();
        private bool _isPreparing;
        private bool _isBlackout;
        private bool _fogPending;
        private bool _suspend;

        public TableScene Draft { get; } = new();
        public TableScene Live { get; } = new();

        /// <summary>Hebt Nebelbereiche hervor, die sich vom Stand der Spieler unterscheiden.</summary>
        public WriteableBitmap? PendingFog { get; private set; }
        public bool HasPendingChanges { get; private set; }
        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        /// <summary>Irgendetwas hat sich geändert; Ansichten zeichnen neu.</summary>
        public event Action? Changed;

        public TableSession()
        {
            Draft.Images.CollectionChanged += (_, e) =>
            {
                foreach (ImageItem i in e.OldItems ?? Array.Empty<object>()) i.PropertyChanged -= ImageChanged;
                foreach (ImageItem i in e.NewItems ?? Array.Empty<object>()) i.PropertyChanged += ImageChanged;
                Notify();
            };
            Live.Fog = Draft.Fog.Clone();
        }

        public bool IsPreparing => _isPreparing;

        /// <summary>Spieltisch komplett schwarz.</summary>
        public bool IsBlackout
        {
            get => _isBlackout;
            set { if (_isBlackout != value) { _isBlackout = value; Changed?.Invoke(); } }
        }

        public void StartPreparing()
        {
            if (_isPreparing) return;
            _isPreparing = true;
            PendingFog = null;
            Notify();
        }

        /// <summary>Zurück in den Live-Modus; offene Änderungen werden übernommen.</summary>
        public void GoLive()
        {
            _isPreparing = false;
            Publish();
        }

        public void Publish()
        {
            SyncState();
            Live.Fog = Draft.Fog.Clone();
            _fogPending = false;
            PendingFog = null;
            Notify();
        }

        public void Discard()
        {
            _suspend = true;
            Draft.Map = Live.Map;
            Draft.Placement = Live.Placement;
            Draft.FogEnabled = Live.FogEnabled;
            Draft.Fog = Live.Fog.Clone();
            while (Draft.Images.Count > 0) Draft.Images.RemoveAt(Draft.Images.Count - 1);
            foreach (var i in Live.Images) Draft.Images.Add(i.Clone());
            _suspend = false;
            _fogPending = false;
            PendingFog = null;
            ClearUndo();
            Notify();
        }

        /// <summary>Mehrere Änderungen als eine behandeln.</summary>
        public void Batch(Action change)
        {
            _suspend = true;
            try { change(); }
            finally { _suspend = false; }
            Notify();
        }

        public void Notify()
        {
            if (_suspend) return;
            if (!_isPreparing) SyncState();
            UpdatePending();
            Changed?.Invoke();
        }

        private void SyncState()
        {
            Live.StageHeight = Draft.StageHeight;
            Live.Map = Draft.Map;
            Live.Placement = Draft.Placement;
            Live.FogEnabled = Draft.FogEnabled;
            Live.Images.Clear();
            foreach (var i in Draft.Images) Live.Images.Add(i.Clone());
        }

        private void UpdatePending()
        {
            bool any = false;
            var live = Live.Images.ToDictionary(i => i.Id);
            _suspend = true;
            foreach (var i in Draft.Images)
            {
                // Ein neues, noch verdecktes Bild ändert für die Spieler nichts
                i.IsPending = live.TryGetValue(i.Id, out var l)
                    ? i.IsVisible != l.IsVisible || (i.IsVisible && i.Pose != l.Pose)
                    : i.IsVisible;
                any |= i.IsPending;
                live.Remove(i.Id);
            }
            _suspend = false;
            HasPendingChanges = _isPreparing &&
                (any || live.Values.Any(i => i.IsVisible) || _fogPending || Draft.FogEnabled != Live.FogEnabled ||
                 Draft.Map != Live.Map || Draft.Placement != Live.Placement);
        }

        private void ImageChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(ImageItem.IsPending)) Notify();
        }

        // ---- Karte ----

        /// <summary>Legt eine andere Karte (oder keine) auf den Tisch, mit frischem Nebel. Lässt sich rückgängig machen.</summary>
        public void SetMap(MapDocument? map, MapPlacement placement, FogLayer? fog = null, bool? fogEnabled = null)
        {
            var old = (Draft.Map, Draft.Placement, Draft.Fog, Draft.FogEnabled);
            var now = (map, placement,
                fog ?? FogLayer.For(map?.Width ?? TableScene.StageWidth, map?.Height ?? Draft.StageHeight),
                fogEnabled ?? Draft.FogEnabled);
            ClearUndo();
            Apply(now);
            PushUndo(() => Apply(old), () => Apply(now));
        }

        private void Apply((MapDocument? Map, MapPlacement Placement, FogLayer Fog, bool FogEnabled) state)
        {
            _suspend = true;
            (Draft.Map, Draft.Placement, Draft.Fog, Draft.FogEnabled) = state;
            if (_isPreparing) _fogPending = true;
            else Live.Fog = Draft.Fog.Clone();
            PendingFog = null;
            _suspend = false;
            Notify();
        }

        /// <summary>Ganze Karte sichtbar.</summary>
        public MapPlacement Fitted(MapDocument map, int rotation)
        {
            bool upright = rotation % 180 == 0;
            double w = upright ? map.Width : map.Height, h = upright ? map.Height : map.Width;
            double scale = Math.Min(TableScene.StageWidth / w, Draft.StageHeight / h);
            return Draft.Placement with { CenterX = TableScene.StageWidth / 2, CenterY = Draft.StageHeight / 2, Scale = scale, Rotation = rotation };
        }

        /// <summary>Karte in gegebener Vergrößerung; <paramref name="focus"/> (0..1) liegt in der Tischmitte, ohne leere Ränder zu zeigen.</summary>
        public MapPlacement Scaled(MapDocument map, MapPlacement p, double scale, Vec focus)
        {
            var offset = new Vector((0.5 - focus.X) * map.Width * scale, (0.5 - focus.Y) * map.Height * scale);
            var turn = Matrix.Identity;
            turn.Rotate(p.Rotation);
            offset = turn.Transform(offset);

            bool upright = p.Rotation % 180 == 0;
            double w = (upright ? map.Width : map.Height) * scale, h = (upright ? map.Height : map.Width) * scale;
            double spareX = Math.Max(0, (w - TableScene.StageWidth) / 2), spareY = Math.Max(0, (h - Draft.StageHeight) / 2);
            return p with
            {
                Scale = scale,
                CenterX = TableScene.StageWidth / 2 + Math.Clamp(offset.X, -spareX, spareX),
                CenterY = Draft.StageHeight / 2 + Math.Clamp(offset.Y, -spareY, spareY)
            };
        }

        public void SetPlacement(MapPlacement placement)
        {
            Draft.Placement = placement;
            Notify();
        }

        public void SetStageHeight(double height)
        {
            if (Math.Abs(Draft.StageHeight - height) < 0.5) return;
            double shift = (height - Draft.StageHeight) / 2;
            Draft.StageHeight = Live.StageHeight = height;
            Batch(() =>
            {
                if (Draft.Map != null) Draft.Placement = Draft.Placement with { CenterY = Draft.Placement.CenterY + shift };
                foreach (var i in Draft.Images) i.Pose = i.Pose with { CenterY = i.Pose.CenterY + shift };
            });
        }

        // ---- Nebel ----

        public void SetFogEnabled(bool enabled)
        {
            Draft.FogEnabled = enabled;
            Notify();
        }

        /// <summary>Nach jeder Zeichenoperation auf Draft.Fog.Data aufrufen.</summary>
        public void FogChanged(PixelRect r)
        {
            if (r.IsEmpty) return;
            Draft.Fog.Refresh(r);
            if (!_isPreparing)
            {
                Live.Fog.Data.Paste(r, Draft.Fog.Data.Copy(r));
                Live.Fog.Refresh(r);
                return;
            }

            bool first = !_fogPending;
            _fogPending = true;
            MarkPending(r);
            if (first) Notify();
        }

        private void MarkPending(PixelRect r)
        {
            FogData draft = Draft.Fog.Data, live = Live.Fog.Data;
            if (Draft.Map != Live.Map || draft.Width != live.Width || draft.Height != live.Height) return;
            PendingFog ??= FogLayer.NewBitmap(draft);
            var pixels = new int[r.Width * r.Height];
            int n = 0;
            for (int y = r.Top; y < r.Bottom; y++)
                for (int x = r.Left; x < r.Right; x++, n++)
                {
                    int i = y * draft.Width + x;
                    if (Math.Abs(draft.Alpha[i] - live.Alpha[i]) > 64) pixels[n] = PendingColor;
                }
            PendingFog.WritePixels(new Int32Rect(r.Left, r.Top, r.Width, r.Height), pixels, r.Width * 4, 0);
        }

        /// <summary>Führt eine abgeschlossene Nebel-Operation aus und macht sie widerrufbar.</summary>
        public void EditFog(Func<FogData, PixelRect> operation)
        {
            var before = Draft.Fog.Data.Clone();
            var changed = operation(Draft.Fog.Data);
            FogChanged(changed);
            PushFogUndo(before, changed);
        }

        public void PushFogUndo(FogData before, PixelRect r)
        {
            if (r.IsEmpty) return;
            var fog = Draft.Fog;
            byte[] old = before.Copy(r), now = fog.Data.Copy(r);
            if (old.AsSpan().SequenceEqual(now)) return;
            void Restore(byte[] part)
            {
                // Nach dem Veröffentlichen bleibt Draft.Fog dasselbe Objekt, die Maske passt also immer
                fog.Data.Paste(r, part);
                FogChanged(r);
            }
            PushUndo(() => Restore(old), () => Restore(now));
        }

        // ---- Bilder ----

        public void AddImages(IReadOnlyList<ImageItem> items)
        {
            void Add() { foreach (var i in items) Draft.Images.Add(i); }
            void Remove() { foreach (var i in items) Draft.Images.Remove(i); }
            Add();
            PushUndo(Remove, Add);
        }

        public void RemoveImages(IReadOnlyList<ImageItem> items)
        {
            var at = items.Select(i => (Item: i, Index: Draft.Images.IndexOf(i))).Where(x => x.Index >= 0).OrderBy(x => x.Index).ToList();
            if (at.Count == 0) return;
            void Remove() { foreach (var x in at) Draft.Images.Remove(x.Item); }
            void Add() { foreach (var x in at) Draft.Images.Insert(Math.Min(x.Index, Draft.Images.Count), x.Item); }
            Remove();
            PushUndo(Add, Remove);
        }

        public void PushPoseUndo(ImageItem item, ImagePose before)
        {
            var after = item.Pose;
            if (before != after) PushUndo(() => item.Pose = before, () => item.Pose = after);
        }

        private (Action Undo, MapPlacement Before, DateTime At)? _lastZoom;

        /// <param name="merge">Schnell aufeinanderfolgende Schritte (Mausrad, Regler) als einen zusammenfassen.</param>
        public void PushPlacementUndo(MapPlacement before, bool merge = false)
        {
            var after = Draft.Placement;
            if (merge && _lastZoom is { } last && DateTime.UtcNow - last.At < TimeSpan.FromSeconds(0.8) &&
                _undo.Count > 0 && _undo.Peek().Undo == last.Undo)
            {
                _undo.Pop();
                before = last.Before;
            }
            _lastZoom = null;
            if (merge && before != after)
            {
                Action undo = () => SetPlacement(before);
                PushUndo(undo, () => SetPlacement(after));
                _lastZoom = (undo, before, DateTime.UtcNow);
                return;
            }
            if (before != after) PushUndo(() => SetPlacement(before), () => SetPlacement(after));
        }

        // ---- Rückgängig ----

        private void PushUndo(Action undo, Action redo)
        {
            _undo.Push((undo, redo));
            _redo.Clear();
            if (_undo.Count > MaxUndo)
            {
                var keep = _undo.Take(MaxUndo).Reverse().ToList();
                _undo.Clear();
                keep.ForEach(_undo.Push);
            }
            Changed?.Invoke();
        }

        public void Undo() => Step(_undo, _redo, true);
        public void Redo() => Step(_redo, _undo, false);

        private void Step(Stack<(Action Undo, Action Redo)> from, Stack<(Action Undo, Action Redo)> to, bool undo)
        {
            if (from.Count == 0) return;
            var step = from.Pop();
            to.Push(step);
            (undo ? step.Undo : step.Redo)();
            Notify();
        }

        public void ClearUndo()
        {
            _undo.Clear();
            _redo.Clear();
        }
    }
}
