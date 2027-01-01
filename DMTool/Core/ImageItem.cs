using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace DMTool.Core
{
    public readonly record struct ImagePose(double CenterX, double CenterY, double Scale, double Rotation);

    /// <summary>Bild auf dem Tisch. Die Position bezeichnet die Bildmitte in Tischkoordinaten.</summary>
    public sealed class ImageItem : INotifyPropertyChanged
    {
        private bool _isVisible;
        private bool _isPending;
        private ImagePose _pose;

        public required Guid Id { get; init; }
        public required string Path { get; init; }
        public required BitmapSource Image { get; init; }
        public string FileName => System.IO.Path.GetFileName(Path);

        public static ImageItem Load(string path) =>
            new() { Id = Guid.NewGuid(), Path = path, Image = MapDocument.Decode(File.ReadAllBytes(path), 4096) };

        /// <summary>Für die Spieler sichtbar.</summary>
        public bool IsVisible
        {
            get => _isVisible;
            set { if (_isVisible != value) { _isVisible = value; Raise(nameof(IsVisible)); } }
        }

        /// <summary>Stand weicht von dem ab, was die Spieler sehen.</summary>
        public bool IsPending
        {
            get => _isPending;
            set { if (_isPending != value) { _isPending = value; Raise(nameof(IsPending)); } }
        }

        public ImagePose Pose
        {
            get => _pose;
            set { if (_pose != value) { _pose = value; Raise(nameof(Pose)); } }
        }

        public double Width => Image.PixelWidth * _pose.Scale;
        public double Height => Image.PixelHeight * _pose.Scale;
        public Rect Rect => new(_pose.CenterX - Width / 2, _pose.CenterY - Height / 2, Width, Height);

        public ImageItem Clone() =>
            new() { Id = Id, Path = Path, Image = Image, _isVisible = _isVisible, _pose = _pose };

        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
