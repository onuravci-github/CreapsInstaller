using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Data;
using System.Windows.Markup;

namespace Creaps.Setup
{
    /// <summary>English/Turkish strings from the embedded Strings.&lt;lang&gt;.txt files ("key=value", \n for a new line, # comments).</summary>
    public sealed class Loc : INotifyPropertyChanged
    {
        public static readonly string[] Languages = { "en", "tr" };
        public static readonly Loc I = new Loc();

        readonly Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>();
        string lang = "en";

        public event PropertyChangedEventHandler PropertyChanged;
        public event Action LanguageChanged;

        Loc()
        {
            foreach (var l in Languages) tables[l] = Load("Strings." + l + ".txt");
        }

        static Dictionary<string, string> Load(string resource)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (s == null) return d;
                using (var r = new StreamReader(s, Encoding.UTF8))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        if (line.Length == 0 || line[0] == '#') continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Replace("\\n", "\n");
                    }
                }
            }
            return d;
        }

        public static string Lang => I.lang;
        public static CultureInfo Culture => CultureInfo.GetCultureInfo(I.lang == "tr" ? "tr-TR" : "en-US");

        /// <summary>Windows display language Turkish → "tr", anything else → "en".</summary>
        public static string SystemLanguage()
        {
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
        }

        public static void SetLanguage(string l)
        {
            if (Array.IndexOf(Languages, l) < 0) l = "en";
            if (I.lang == l) return;
            I.lang = l;
            I.PropertyChanged?.Invoke(I, new PropertyChangedEventArgs("Item[]"));
            I.LanguageChanged?.Invoke();
        }

        public string this[string key] => T(key);

        public static string T(string key)
        {
            string v;
            if (I.tables[I.lang].TryGetValue(key, out v)) return v;
            if (I.tables["en"].TryGetValue(key, out v)) return v;
            return key;
        }

        public static string F(string key, params object[] args) => string.Format(Culture, T(key), args);

        public static string Size(long bytes)
        {
            var c = Culture;
            if (bytes < 1024 * 1024) return string.Format(c, "{0:0} KB", Math.Max(1, bytes / 1024.0));
            if (bytes < 1024L * 1024 * 1024) return string.Format(c, bytes < 10L * 1024 * 1024 ? "{0:0.0} MB" : "{0:0} MB", bytes / (1024.0 * 1024));
            double gb = bytes / (1024.0 * 1024 * 1024);
            if (gb < 10) return string.Format(c, "{0:0.0} GB", gb);
            if (gb < 1000) return string.Format(c, "{0:0} GB", gb);
            return string.Format(c, "{0:0.0} TB", gb / 1024);
        }
    }

    /// <summary>XAML: Text="{l:T welcome.install}" — follows live language changes.</summary>
    public sealed class T : MarkupExtension
    {
        public string Key { get; set; }
        public T() { }
        public T(string key) { Key = key; }
        public override object ProvideValue(IServiceProvider sp)
        {
            var b = new Binding("[" + Key + "]") { Source = Loc.I, Mode = BindingMode.OneWay };
            return b.ProvideValue(sp);
        }
    }
}
