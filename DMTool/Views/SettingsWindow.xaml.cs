using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using DMTool.Core;

namespace DMTool.Views
{
    public partial class SettingsWindow : Window
    {
        private readonly Settings _settings;
        private readonly MonitorInfo? _initial;

        public SettingsWindow(Settings settings)
        {
            _settings = settings;
            InitializeComponent();
            DarkTitleBar.Apply(this);

            var all = Monitors.All();
            Screens.ItemsSource = all;
            Screens.SelectedItem = _initial = Monitors.FindTable(all, settings.TableScreenId, settings.TableScreenName);
            double diagonal = settings.TableDiagonal > 0 ? settings.TableDiagonal : Math.Round(_initial?.DiagonalInches ?? 0);
            Diagonal.Text = diagonal > 0 ? diagonal.ToString("0.#") : "";
            Screens.SelectionChanged += (_, _) =>
            {
                // Anderer Bildschirm, andere Größe: die von Windows gemeldete Diagonale vorschlagen
                if (Screens.SelectedItem is MonitorInfo { DiagonalInches: > 0 } m) Diagonal.Text = m.DiagonalInches.ToString("0");
            };
            Transparent.IsChecked = settings.TransparentWithoutMap;
            MapCovered.IsChecked = settings.NewMapCovered;
            ImagesHidden.IsChecked = settings.NewImagesHidden;
            RandomPlacement.IsChecked = settings.RandomPlacement;
            ImageSize.Value = settings.MaxImageSize;
            ExplorerEntry.IsChecked = settings.InstallContextMenu;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            // Nur eine bewusste Wahl festhalten, sonst weiter automatisch suchen
            if (Screens.SelectedItem is MonitorInfo m && m != _initial)
            {
                _settings.TableScreenId = m.Id;
                _settings.TableScreenName = m.Name;
            }
            _settings.TableDiagonal = double.TryParse(Diagonal.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) && d is > 5 and < 300 ? d : 0;
            _settings.TransparentWithoutMap = Transparent.IsChecked == true;
            _settings.NewMapCovered = MapCovered.IsChecked == true;
            _settings.NewImagesHidden = ImagesHidden.IsChecked == true;
            _settings.RandomPlacement = RandomPlacement.IsChecked == true;
            _settings.MaxImageSize = Math.Round(ImageSize.Value);

            bool install = ExplorerEntry.IsChecked == true;
            if (install != _settings.InstallContextMenu)
            {
                try
                {
                    ExplorerMenu.Apply(install);
                    _settings.InstallContextMenu = install;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"Der Explorer-Eintrag ließ sich nicht ändern.\n\n{ex.Message}", "DM Tool", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            DialogResult = true;
        }
    }
}
