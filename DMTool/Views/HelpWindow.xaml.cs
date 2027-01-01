using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DMTool.Views
{
    public partial class HelpWindow : Window
    {
        private static HelpWindow? _open;

        private HelpWindow()
        {
            InitializeComponent();
            DarkTitleBar.Apply(this);
            Topics.ItemsSource = HelpContent.Topics;
            Topics.SelectedIndex = 0;
            Closed += (_, _) => _open = null;
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key is Key.Escape or Key.F1) Close();
            };
        }

        /// <summary>Bleibt neben dem Hauptfenster offen, damit man beim Lesen ausprobieren kann.</summary>
        public static void ShowFor(Window owner)
        {
            _open ??= new HelpWindow { Owner = owner };
            _open.Show();
            _open.Activate();
        }

        private void Topics_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Topics.SelectedItem is not HelpTopic topic) return;
            Heading.Text = topic.Title;
            Entries.ItemsSource = topic.Entries.ToList();
            Page.ScrollToTop();
        }
    }
}
