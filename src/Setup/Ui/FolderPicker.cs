using System.Windows;

namespace Creaps.Setup.Ui
{
    /// <summary>Shows the installer's own folder picker (not the Windows dialog, which doesn't match the design or the language).</summary>
    static class FolderPicker
    {
        public static string Pick(Window owner, string start, string appName)
        {
            var w = new FolderPickerWindow(new FolderPickerModel(start, appName)) { Owner = owner };
            return w.ShowDialog() == true ? w.Model.Result : null;
        }
    }
}
