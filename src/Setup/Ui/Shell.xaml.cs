using System.Windows;
using System.Windows.Controls;

namespace Creaps.Setup.Ui
{
    public partial class Shell : UserControl, IShell
    {
        public Shell() { InitializeComponent(); }
        public FrameworkElement DragArea => TitleBar;
        public FlameView[] Flames => new[] { Flame, FlameGlow };
        void Minimize_Click(object s, RoutedEventArgs e) => Window.GetWindow(this).WindowState = WindowState.Minimized;
        void Close_Click(object s, RoutedEventArgs e) => Window.GetWindow(this).Close();
    }

    public interface IShell
    {
        FrameworkElement DragArea { get; }
        FlameView[] Flames { get; }
    }
}
