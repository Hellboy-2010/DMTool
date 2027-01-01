using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Animation;
using DMTool.Core;

namespace DMTool.Views
{
    /// <summary>Startbild; ein Klick oder Tastendruck überspringt es.</summary>
    public partial class SplashWindow : Window
    {
        public static readonly DependencyProperty RevealProperty =
            DependencyProperty.Register(nameof(Reveal), typeof(double), typeof(SplashWindow), new PropertyMetadata(20.0));

        private readonly TaskCompletionSource _skipped = new();

        public double Reveal
        {
            get => (double)GetValue(RevealProperty);
            set => SetValue(RevealProperty, value);
        }

        public SplashWindow()
        {
            InitializeComponent();
            VersionText.Text = "Version " + AppInfo.Version;
            AuthorText.Text = AppInfo.Author;
            NoticeText.Text = AppInfo.AiNotice;
            MouseDown += (_, _) => _skipped.TrySetResult();
            KeyDown += (_, _) => _skipped.TrySetResult();
            Closed += (_, _) => _skipped.TrySetResult();
            Loaded += (_, _) => BeginAnimation(RevealProperty, new DoubleAnimation(20, 235, TimeSpan.FromSeconds(1.6))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }

        public Task WaitAsync(TimeSpan duration) => Task.WhenAny(_skipped.Task, Task.Delay(duration));
    }
}
