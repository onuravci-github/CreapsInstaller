using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Creaps.Setup.Ui
{
    public partial class FolderPickerWindow : Window
    {
        public FolderPickerModel Model { get; }

        public FolderPickerWindow(FolderPickerModel model)
        {
            InitializeComponent();
            Model = model;
            DataContext = model;
            Card.Clip = new RectangleGeometry(new Rect(0, 0, Card.Width, Card.Height), 16, 16);
            TitleBar.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            model.Done += ok => { DialogResult = ok; };
            model.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(FolderPickerModel.IsEditingPath) && model.IsEditingPath)
                    Dispatcher.BeginInvoke(new System.Action(() => { PathBox.Focus(); PathBox.SelectAll(); }));
                if (e.PropertyName == nameof(FolderPickerModel.Current))
                    Dispatcher.BeginInvoke(new System.Action(() => { CrumbScroll.ScrollToRightEnd(); FolderList.Focus(); }));
            };
            Loaded += (s, e) => { CrumbScroll.ScrollToRightEnd(); FolderList.Focus(); };
            PreviewKeyDown += OnPreviewKey;
        }

        void OnPreviewKey(object sender, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox) return;
            if (e.Key == Key.Back) { Model.Up(); e.Handled = true; }
            else if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control) { Model.EditPathCommand.Execute(null); e.Handled = true; }
        }

        void PathBar_Click(object sender, MouseButtonEventArgs e)
        {
            // A click on a breadcrumb navigates; a click on the bar's empty space edits the path.
            if (e.OriginalSource is FrameworkElement fe && fe.TemplatedParent is Button) return;
            if (!Model.IsEditingPath) Model.EditPathCommand.Execute(null);
        }

        void Crumb_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is Crumb c) Model.Navigate(c.Path);
            e.Handled = true;
        }

        void PathBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { Model.GoToTypedPath(); e.Handled = true; }
            else if (e.Key == Key.Escape) { Model.CancelPathEdit(); FolderList.Focus(); e.Handled = true; }
        }

        void PathBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e) { if (Model.IsEditingPath) Model.CancelPathEdit(); }

        void Drive_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (e.AddedItems.Count == 1 && e.AddedItems[0] is DriveItem d && (Model.CurrentDrive == null || Model.CurrentDrive.Root != d.Root))
                Model.Navigate(d.Root);
        }

        void Folder_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject o && ItemsControl.ContainerFromElement(FolderList, o) is ListBoxItem item)
                Model.Open(item.DataContext as FolderItem);
        }

        void Folder_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Model.Selected != null && !Model.Selected.IsEditing) { Model.Open(Model.Selected); e.Handled = true; }
        }

        void RenameBox_Loaded(object sender, RoutedEventArgs e)
        {
            var box = (TextBox)sender;
            if (box.IsVisible) { box.Focus(); box.SelectAll(); }
            box.IsVisibleChanged += (s, a) => { if (box.IsVisible) { box.Focus(); box.SelectAll(); } };
        }

        void RenameBox_KeyDown(object sender, KeyEventArgs e)
        {
            var item = ((FrameworkElement)sender).DataContext as FolderItem;
            if (e.Key == Key.Enter) { Model.CommitRename(item); FolderList.Focus(); e.Handled = true; }
            else if (e.Key == Key.Escape) { if (item != null) item.EditName = item.Name; Model.CommitRename(item); FolderList.Focus(); e.Handled = true; }
        }

        void RenameBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => Model.CommitRename(((FrameworkElement)sender).DataContext as FolderItem);
    }
}
