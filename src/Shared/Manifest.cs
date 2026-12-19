using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace Creaps.Setup
{
    /// <summary>Describes one app: written by the app's repo as manifest.json, embedded into its Setup.exe by creaps-pack.</summary>
    [DataContract]
    public sealed class Manifest
    {
        /// <summary>Stable identity, "Creaps.&lt;Name&gt;". Used for the uninstall key and the shortcut's AppUserModelID.</summary>
        [DataMember(Name = "id", Order = 1)] public string Id;
        [DataMember(Name = "name", Order = 2)] public string Name;
        [DataMember(Name = "version", Order = 3)] public string Version;
        [DataMember(Name = "publisher", Order = 4, EmitDefaultValue = false)] public string Publisher;
        /// <summary>Main executable, relative to the install folder.</summary>
        [DataMember(Name = "exe", Order = 5)] public string Exe;
        /// <summary>One-line description per language ("en", "tr").</summary>
        [DataMember(Name = "description", Order = 6)] public Dictionary<string, string> Description;
        /// <summary>Optional, currently unused: the installer uses one Creaps color scheme for every app. "#RRGGBB".</summary>
        [DataMember(Name = "accent", Order = 7)] public string Accent;
        /// <summary>Path of the .ico (relative to manifest.json when packing; stored as .creaps/app.ico inside the payload).</summary>
        [DataMember(Name = "icon", Order = 8)] public string Icon;
        /// <summary>"net10-desktop", "netfx472" or "none".</summary>
        [DataMember(Name = "runtime", Order = 9)] public string Runtime;
        /// <summary>Arguments that ask a running instance to exit cleanly, e.g. "--quit". Optional.</summary>
        [DataMember(Name = "quitArgs", Order = 10, EmitDefaultValue = false)] public string QuitArgs;
        /// <summary>Extra process names to close before install/uninstall (only ones started from the install folder).</summary>
        [DataMember(Name = "processes", Order = 11, EmitDefaultValue = false)] public List<string> Processes;
        /// <summary>Processes that conflict with the app; the user is warned, they are never closed.</summary>
        [DataMember(Name = "conflicts", Order = 12, EmitDefaultValue = false)] public List<Conflict> Conflicts;
        /// <summary>Registry keys the app creates (e.g. "HKCU\Software\Classes\...\shell\Creaps.Painter"); deleted on uninstall.</summary>
        [DataMember(Name = "registryKeys", Order = 13, EmitDefaultValue = false)] public List<string> RegistryKeys;
        /// <summary>Value names under HKCU\...\CurrentVersion\Run the app creates; deleted on uninstall.</summary>
        [DataMember(Name = "runValues", Order = 14, EmitDefaultValue = false)] public List<string> RunValues;
        /// <summary>Arguments to run the installed exe with after install (e.g. "--register"). Optional.</summary>
        [DataMember(Name = "afterInstall", Order = 15, EmitDefaultValue = false)] public string AfterInstall;
        /// <summary>Arguments to run the installed exe with before uninstall (e.g. "--unregister"). Optional.</summary>
        [DataMember(Name = "beforeUninstall", Order = 16, EmitDefaultValue = false)] public string BeforeUninstall;
        /// <summary>The user's data folders (environment variables allowed). Deleted on uninstall only if the user asks.</summary>
        [DataMember(Name = "dataFolders", Order = 17, EmitDefaultValue = false)] public List<string> DataFolders;
        /// <summary>Pack only: the publish folder, relative to manifest.json. creaps-pack --source overrides it.</summary>
        [DataMember(Name = "source", Order = 18, EmitDefaultValue = false)] public string Source;
        /// <summary>Pack only: wildcard patterns (relative paths) left out of the payload, e.g. "*.pdb".</summary>
        [DataMember(Name = "exclude", Order = 19, EmitDefaultValue = false)] public List<string> Exclude;
        /// <summary>Single registry values the app creates under a shared key (e.g. a ProgId under .png\OpenWithProgids); deleted on uninstall.</summary>
        [DataMember(Name = "registryValues", Order = 21, EmitDefaultValue = false)] public List<RegistryValue> RegistryValues;
        /// <summary>Pack only: more folders to ship, e.g. { "source": "deps/ffmpeg", "target": "ffmpeg" }.</summary>
        [DataMember(Name = "include", Order = 22, EmitDefaultValue = false)] public List<Include> Includes;

        [DataContract]
        public sealed class RegistryValue
        {
            [DataMember(Name = "key", Order = 1)] public string Key;
            [DataMember(Name = "name", Order = 2)] public string Name;
        }

        [DataContract]
        public sealed class Include
        {
            /// <summary>Folder relative to manifest.json.</summary>
            [DataMember(Name = "source", Order = 1)] public string Source;
            /// <summary>Folder inside the install folder ("" = the install folder itself).</summary>
            [DataMember(Name = "target", Order = 2, EmitDefaultValue = false)] public string Target;
        }

        /// <summary>"owner/repo" on GitHub whose Releases carry the app's updates, e.g. "onuravci-github/Cutline". Optional.</summary>
        [DataMember(Name = "updateRepo", Order = 23, EmitDefaultValue = false)] public string UpdateRepo;

        /// <summary>Filled by creaps-pack: total size of the installed files in bytes.</summary>
        [DataMember(Name = "installedBytes", Order = 20, EmitDefaultValue = false)] public long InstalledBytes;
        /// <summary>Set by creaps-pack: the version of the installer engine in this setup (none before 0.0.4).</summary>
        [DataMember(Name = "installerVersion", Order = 21, EmitDefaultValue = false)] public string InstallerVersion;

        [DataContract]
        public sealed class Conflict
        {
            [DataMember(Name = "process", Order = 1)] public string Process;
            [DataMember(Name = "message", Order = 2)] public Dictionary<string, string> Message;
        }

        public string Text(Dictionary<string, string> d, string lang)
        {
            if (d == null) return "";
            string s;
            if (d.TryGetValue(lang, out s) && !string.IsNullOrEmpty(s)) return s;
            if (d.TryGetValue("en", out s)) return s;
            foreach (var v in d.Values) return v;
            return "";
        }

        static DataContractJsonSerializer Serializer()
        {
            return new DataContractJsonSerializer(typeof(Manifest), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
        }

        public static Manifest Parse(string json)
        {
            // Allow // comments in hand-written manifests.
            json = Regex.Replace(json, @"^\s*//.*$", "", RegexOptions.Multiline);
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var m = (Manifest)Serializer().ReadObject(ms);
                m.Validate();
                return m;
            }
        }

        public string ToJson()
        {
            using (var ms = new MemoryStream())
            {
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true, "  "))
                    Serializer().WriteObject(w, this);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Name) || Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("manifest: 'name' is missing or not a valid folder name.");
            if (string.IsNullOrWhiteSpace(Id)) Id = "Creaps." + Name;
            if (string.IsNullOrWhiteSpace(Version)) throw new InvalidDataException("manifest: 'version' is missing.");
            if (string.IsNullOrWhiteSpace(Exe)) throw new InvalidDataException("manifest: 'exe' is missing.");
            if (string.IsNullOrWhiteSpace(Publisher)) Publisher = "Creaps";
            if (string.IsNullOrWhiteSpace(Runtime)) Runtime = "none";
            if (Runtime != "net10-desktop" && Runtime != "netfx472" && Runtime != "none")
                throw new InvalidDataException("manifest: 'runtime' must be net10-desktop, netfx472 or none.");
            if (!string.IsNullOrWhiteSpace(Accent) && !Regex.IsMatch(Accent, "^#[0-9A-Fa-f]{6}$"))
                throw new InvalidDataException("manifest: 'accent' must look like #RRGGBB.");
            if (Description == null) Description = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(UpdateRepo) && !Regex.IsMatch(UpdateRepo, @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$"))
                throw new InvalidDataException("manifest: 'updateRepo' must look like owner/repo.");
        }
    }
}
