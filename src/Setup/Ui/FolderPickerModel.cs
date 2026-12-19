using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Input;
using Creaps.Setup.Engine;

namespace Creaps.Setup.Ui
{
    public sealed class DriveItem
    {
        public string Root { get; set; }
        public string Label { get; set; }
        public string FreeText { get; set; }
        public double Used { get; set; }
    }

    public sealed class Crumb
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public bool IsLast { get; set; }
    }

    public sealed class FolderItem : Notify
    {
        string name, editName; bool editing;
        public string Name { get => name; set => Set(ref name, value); }
        public string FullPath { get; set; }
        public bool IsEditing { get => editing; set => Set(ref editing, value); }
        public string EditName { get => editName; set => Set(ref editName, value); }
    }

    /// <summary>The installer's own folder picker: drives, folders, a clickable/editable path, New folder, write check.</summary>
    public sealed class FolderPickerModel : Themed
    {
        readonly string appName;
        string current, warning, pathText;
        FolderItem selected;
        bool editingPath, writable = true;

        public FolderPickerModel(string start, string appName)
        {
            this.appName = appName;
            UpCommand = new Command(Up, () => current != null && Directory.GetParent(current) != null);
            NewFolderCommand = new Command(NewFolder, () => current != null && writable && !Items.Any(i => i.IsEditing));
            SelectCommand = new Command(() => { Result = Target; Done?.Invoke(true); }, () => CanSelect);
            CancelCommand = new Command(() => Done?.Invoke(false));
            EditPathCommand = new Command(() => { PathText = current; IsEditingPath = true; });
            LoadDrives();
            Navigate(NearestExisting(start) ?? Drives.FirstOrDefault()?.Root);
        }

        public event Action<bool> Done;
        public string Result { get; private set; }

        public ICommand UpCommand { get; }
        public ICommand NewFolderCommand { get; }
        public ICommand SelectCommand { get; }
        public ICommand CancelCommand { get; }
        public ICommand EditPathCommand { get; }

        public ObservableCollection<DriveItem> Drives { get; } = new ObservableCollection<DriveItem>();
        public ObservableCollection<FolderItem> Items { get; } = new ObservableCollection<FolderItem>();
        public ObservableCollection<Crumb> Crumbs { get; } = new ObservableCollection<Crumb>();

        public string Current => current;
        public DriveItem CurrentDrive => Drives.FirstOrDefault(d => current != null && current.StartsWith(d.Root, StringComparison.OrdinalIgnoreCase));

        public FolderItem Selected
        {
            get => selected;
            set { if (Set(ref selected, value)) Refresh(); }
        }

        /// <summary>The folder "Select" returns: the highlighted folder, else the one being shown.</summary>
        public string Target => selected != null && !selected.IsEditing ? selected.FullPath : current;

        public string InstallToText => Target == null ? "" : Loc.F("picker.installto", PathTrim.Fit(InstallPath(Target), 470, 12));
        public string Warning { get => warning; private set { if (Set(ref warning, value)) Raise(nameof(HasWarning)); } }
        public bool HasWarning => !string.IsNullOrEmpty(warning);
        public bool CanSelect => Target != null && writable && !HasWarning && !Items.Any(i => i.IsEditing);
        public bool IsEmpty => Items.Count == 0 && !HasWarning;

        public bool IsEditingPath { get => editingPath; set => Set(ref editingPath, value); }
        public string PathText { get => pathText; set => Set(ref pathText, value); }

        string InstallPath(string folder) =>
            Path.GetFileName(folder.TrimEnd('\\')).Equals(appName, StringComparison.OrdinalIgnoreCase) ? folder : Path.Combine(folder, appName);

        void LoadDrives()
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable)) continue;
                    string label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? Loc.T("picker.localdisk") : d.VolumeLabel;
                    Drives.Add(new DriveItem
                    {
                        Root = d.RootDirectory.FullName,
                        Label = label + " (" + d.Name.TrimEnd('\\') + ")",
                        FreeText = Loc.F("picker.free", Loc.Size(d.AvailableFreeSpace), Loc.Size(d.TotalSize)),
                        Used = d.TotalSize > 0 ? 1 - (double)d.TotalFreeSpace / d.TotalSize : 0,
                    });
                }
                catch { }
            }
        }

        static string NearestExisting(string p)
        {
            try
            {
                while (!string.IsNullOrEmpty(p) && !Directory.Exists(p)) p = Path.GetDirectoryName(p);
                return string.IsNullOrEmpty(p) ? null : Path.GetFullPath(p);
            }
            catch { return null; }
        }

        public void Navigate(string path)
        {
            if (path == null) return;
            path = Path.GetFullPath(path);
            var list = new System.Collections.Generic.List<FolderItem>();
            try
            {
                foreach (var d in new DirectoryInfo(path).EnumerateDirectories())
                {
                    // Hidden and system folders stay out of sight.
                    if ((d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    list.Add(new FolderItem { Name = d.Name, FullPath = d.FullName });
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is IOException || e is System.Security.SecurityException)
            {
                Log.Write("picker: can't list " + path + ": " + e.Message);
                Warning = Loc.T("picker.denied");
                return;
            }
            current = path;
            Items.Clear();
            foreach (var i in list.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)) Items.Add(i);
            selected = null;
            IsEditingPath = false;
            BuildCrumbs();
            Raise(nameof(Current)); Raise(nameof(Selected)); Raise(nameof(CurrentDrive));
            Refresh();
        }

        void BuildCrumbs()
        {
            Crumbs.Clear();
            var parts = current.TrimEnd('\\').Split('\\');
            var shown = DisplayPaths.Map(current).TrimEnd('\\').Split('\\');
            string acc = "";
            for (int i = 0; i < parts.Length; i++)
            {
                acc = i == 0 ? parts[0] + "\\" : Path.Combine(acc, parts[i]);
                // Names come from the displayed path (same as the real one outside screenshot runs).
                int j = shown.Length - parts.Length + i;
                if (j < 0) continue;
                Crumbs.Add(new Crumb { Name = j == 0 ? shown[0] : shown[j], Path = acc, IsLast = i == parts.Length - 1 });
            }
            if (shown.Length > parts.Length)
                for (int k = shown.Length - parts.Length - 1; k >= 0; k--)
                    Crumbs.Insert(0, new Crumb { Name = shown[k], Path = parts[0] + "\\", IsLast = false });
        }

        public void Up()
        {
            var parent = Directory.GetParent(current);
            if (parent == null) return;
            string from = current;
            Navigate(parent.FullName);
            Selected = Items.FirstOrDefault(i => string.Equals(i.FullPath, from, StringComparison.OrdinalIgnoreCase));
        }

        public void Open(FolderItem item)
        {
            if (item != null && !item.IsEditing) Navigate(item.FullPath);
        }

        public void GoToTypedPath()
        {
            var p = (PathText ?? "").Trim().Trim('"');
            try { p = Environment.ExpandEnvironmentVariables(p); } catch { }
            if (p.Length > 0 && Directory.Exists(p)) { Warning = null; Navigate(p); }
            else Warning = Loc.T("picker.notfound");
        }

        public void CancelPathEdit() { IsEditingPath = false; Refresh(); }

        void NewFolder()
        {
            string baseName = Loc.T("picker.newname"), name = baseName;
            for (int n = 2; Directory.Exists(Path.Combine(current, name)); n++) name = baseName + " (" + n + ")";
            try
            {
                var full = Path.Combine(current, name);
                Directory.CreateDirectory(full);
                var item = new FolderItem { Name = name, FullPath = full, EditName = name, IsEditing = true };
                Items.Insert(0, item);
                Selected = item;
                Raise(nameof(IsEmpty));
            }
            catch (Exception e) { Log.Write("picker: new folder failed: " + e.Message); Warning = Loc.T("picker.noaccess"); }
        }

        /// <summary>Finishes renaming a new folder (Enter or focus lost).</summary>
        public void CommitRename(FolderItem item)
        {
            if (item == null || !item.IsEditing) return;
            string name = (item.EditName ?? "").Trim();
            if (name.Length > 0 && name != item.Name)
            {
                if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name == "." || name == "..") { Warning = Loc.T("picker.badname"); return; }
                try
                {
                    var target = Path.Combine(current, name);
                    Directory.Move(item.FullPath, target);
                    item.Name = name; item.FullPath = target;
                }
                catch (Exception e) { Log.Write("picker: rename failed: " + e.Message); Warning = Loc.T("picker.badname"); return; }
            }
            item.IsEditing = false;
            Warning = null;
            Refresh();
        }

        void Refresh()
        {
            var t = Target;
            writable = t != null && CanWrite(t);
            if (!writable) Warning = Loc.T("picker.noaccess");
            else if (warning == Loc.T("picker.noaccess") || warning == Loc.T("picker.denied")) Warning = null;
            Raise(nameof(InstallToText)); Raise(nameof(CanSelect)); Raise(nameof(IsEmpty)); Raise(nameof(Target));
            CommandManager.InvalidateRequerySuggested();
        }

        /// <summary>Can the current user create files here without admin rights?</summary>
        public static bool CanWrite(string folder)
        {
            try
            {
                var probe = Path.Combine(folder, ".creaps-write-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
                return true;
            }
            catch { return false; }
        }
    }
}
