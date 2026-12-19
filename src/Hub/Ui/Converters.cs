using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Creaps.Hub
{
    public sealed class Scale : IValueConverter
    {
        public static readonly Scale I = new Scale();
        public object Convert(object v, Type t, object p, CultureInfo c) =>
            Math.Max(0, Math.Min(1, System.Convert.ToDouble(v))) * double.Parse((string)p, CultureInfo.InvariantCulture);
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }

    public sealed class NotVis : IValueConverter
    {
        public static readonly NotVis I = new NotVis();
        public object Convert(object v, Type t, object p, CultureInfo c) => (bool)v ? Visibility.Collapsed : Visibility.Visible;
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }
}

namespace Creaps.Hub
{
    public sealed class NotBool : System.Windows.Data.IValueConverter
    {
        public static readonly NotBool I = new NotBool();
        public object Convert(object v, System.Type t, object p, System.Globalization.CultureInfo c) => !(bool)v;
        public object ConvertBack(object v, System.Type t, object p, System.Globalization.CultureInfo c) => !(bool)v;
    }
}
